using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Launcher.Core;

public static class DiagnosticsService
{
    public static async Task<DiagnosticReport> RunAsync(Profile profile, LauncherSettings settings)
    {
        var tcp = await Task.Run(PortProbe.GetListeningPids).ConfigureAwait(false);
        var udp = await Task.Run(PortProbe.GetUdpListeningPids).ConfigureAwait(false);

        var ports = new List<PortDiagnostic>();
        var seen = new HashSet<int>();
        foreach (var def in profile.Services.OrderBy(s => s.Order))
        {
            foreach (var port in def.Ports)
            {
                if (port <= 0 || !seen.Add(port)) continue;
                ports.Add(ProbePort(profile, def, port, false, tcp, udp));
            }
            foreach (var port in def.RconPorts)
            {
                if (port <= 0 || def.Ports.Contains(port) || !seen.Add(port)) continue;
                ports.Add(ProbePort(profile, def, port, true, tcp, udp));
            }
        }

        var mysql = await CheckMysqlAsync(profile, settings, tcp).ConfigureAwait(false);
        var network = await CheckNetworkAsync(profile, settings).ConfigureAwait(false);
        return new DiagnosticReport
        {
            GeneratedAt = DateTime.Now,
            Ports = ports.OrderByDescending(p => p.InUse).ThenBy(p => p.Port).ToList(),
            Mysql = mysql,
            Network = network,
        };
    }

    private static PortDiagnostic ProbePort(Profile profile, ServiceDefinition def, int port, bool isRcon,
        Dictionary<int, int> tcp, Dictionary<int, int> udp)
    {
        var pid = 0;
        if (tcp.TryGetValue(port, out var tcpPid) && tcpPid > 0) pid = tcpPid;
        else if (udp.TryGetValue(port, out var udpPid) && udpPid > 0) pid = udpPid;

        var inUse = pid > 0;
        if (!inUse && !udp.ContainsKey(port) && PortProbe.IsOpen(port, 120)) inUse = true;

        var processName = "";
        var processPath = "";
        var isOurs = false;
        var unknownOwner = false;
        if (pid > 0)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                processName = process.ProcessName;
                try { processPath = process.MainModule?.FileName ?? ""; } catch { }
                if (processPath.Length == 0) unknownOwner = true;
                else isOurs = IsUnderRoot(processPath, profile.Root);
            }
            catch
            {
                unknownOwner = true;
            }
        }
        else if (inUse)
        {
            unknownOwner = true;
        }

        return new PortDiagnostic
        {
            Port = port,
            ServiceId = def.Id,
            ServiceLabel = def.Label,
            IsRcon = isRcon,
            InUse = inUse,
            Pid = pid,
            ProcessName = processName,
            ProcessPath = processPath,
            IsOurs = isOurs,
            IsUnknownOwner = unknownOwner,
        };
    }

    private static bool IsUnderRoot(string path, string root)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<MysqlDiagnostic> CheckMysqlAsync(Profile profile, LauncherSettings settings)
    {
        var tcp = await Task.Run(PortProbe.GetListeningPids).ConfigureAwait(false);
        return await CheckMysqlAsync(profile, settings, tcp).ConfigureAwait(false);
    }

    private static async Task<MysqlDiagnostic> CheckMysqlAsync(Profile profile, LauncherSettings settings, Dictionary<int, int> tcp)
    {
        var mysqlDef = profile.Services.FirstOrDefault(s => s.Id == "mysql");
        var port = mysqlDef?.Ports.FirstOrDefault() ?? settings.MySqlPort;
        var portOpen = tcp.ContainsKey(port) || PortProbe.IsOpen(port, 200);

        var helper = mysqlDef?.StopHelper ?? "";
        if (string.IsNullOrEmpty(helper) || !File.Exists(helper))
        {
            var candidates = new[]
            {
                Path.Combine(profile.Root, "Xampp", "mysql", "bin", "mysqladmin.exe"),
                Path.Combine(profile.Root, "xampp", "mysql", "bin", "mysqladmin.exe"),
            };
            helper = candidates.FirstOrDefault(File.Exists) ?? "";
        }

        ReadDbCredentials(profile.Root, out var user, out var password);
        var loginChecked = portOpen && helper.Length > 0 && File.Exists(helper);
        var loginOk = false;
        var message = "";
        if (loginChecked)
            (loginOk, message) = await RunMysqlAdminPingAsync(helper, port, user, password).ConfigureAwait(false);

        var logPath = FindMysqlErrorLog(profile.Root);
        var logTail = ReadTail(logPath, 12);
        return new MysqlDiagnostic
        {
            Port = port,
            PortOpen = portOpen,
            LoginChecked = loginChecked,
            LoginOk = loginOk,
            Message = message,
            ErrorLogPath = logPath,
            ErrorLogTail = logTail,
        };
    }

    internal static void ReadDbCredentials(string root, out string user, out string password)
    {
        user = "root";
        password = "";
        foreach (var rel in new[]
                 {
                     Path.Combine("Xampp", "htdocs", "config.cfg"),
                     Path.Combine("xampp", "htdocs", "config.cfg"),
                     Path.Combine("htdocs", "config.cfg"),
                 })
        {
            var path = Path.Combine(root, rel);
            if (!File.Exists(path)) continue;
            try
            {
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('[')) continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq).Trim();
                    var value = line.Substring(eq + 1).Trim().Trim('"');
                    if (key.Equals("user", StringComparison.OrdinalIgnoreCase)) user = value;
                    else if (key.Equals("password", StringComparison.OrdinalIgnoreCase)) password = value;
                }
                return;
            }
            catch
            {
                return;
            }
        }
    }

    private static async Task<(bool Ok, string Message)> RunMysqlAdminPingAsync(string helper, int port, string user, string password)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = helper,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-h");
            psi.ArgumentList.Add("127.0.0.1");
            psi.ArgumentList.Add("-P");
            psi.ArgumentList.Add(port.ToString());
            psi.ArgumentList.Add("-u");
            psi.ArgumentList.Add(user);
            psi.ArgumentList.Add("--password=" + password);
            psi.ArgumentList.Add("ping");

            using var process = Process.Start(psi);
            if (process is null) return (false, "mysqladmin did not start");
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return (false, "timeout");
            }
            var output = (await stdoutTask.ConfigureAwait(false)) + "\n" + (await stderrTask.ConfigureAwait(false));
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.Contains("Using a password", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var message = string.Join(" ", lines);
            if (message.Length > 240) message = message.Substring(0, 240) + "…";
            return (process.ExitCode == 0, message);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string FindMysqlErrorLog(string root)
    {
        var candidates = new List<string>();
        foreach (var rel in new[] { Path.Combine("Xampp", "mysql"), Path.Combine("xampp", "mysql") })
        {
            var mysqlDir = Path.Combine(root, rel);
            candidates.Add(Path.Combine(mysqlDir, "data", "mysql_error.log"));
            candidates.Add(Path.Combine(mysqlDir, "mysql_error.log"));
        }
        try
        {
            var iniPaths = new[]
            {
                Path.Combine(root, "Xampp", "mysql", "bin", "my.ini"),
                Path.Combine(root, "xampp", "mysql", "bin", "my.ini"),
            };
            foreach (var ini in iniPaths)
            {
                if (!File.Exists(ini)) continue;
                foreach (var raw in File.ReadAllLines(ini))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('#') || line.StartsWith(';')) continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq).Trim();
                    var value = line.Substring(eq + 1).Trim().Trim('"');
                    if (key.Equals("log-error", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                    {
                        var candidate = Path.IsPathRooted(value) ? value : Path.Combine(root, "Xampp", "mysql", value.Replace('/', '\\'));
                        candidates.Add(candidate);
                    }
                    else if (key.Equals("datadir", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                    {
                        var dir = value.Replace('/', '\\');
                        candidates.Add(Path.Combine(dir, "mysql_error.log"));
                    }
                }
            }
        }
        catch
        {
            // список кандидатов уже содержит стандартные пути
        }
        return candidates.Where(File.Exists).OrderByDescending(File.GetLastWriteTime).FirstOrDefault() ?? "";
    }

    private const string FirewallRuleTcp = "BF-Portable TCP";
    private const string FirewallRuleUdp = "BF-Portable UDP";

    private static string FindPortalConfig(string root)
    {
        var candidates = new[]
        {
            Path.Combine(root, "Xampp", "htdocs", "config.cfg"),
            Path.Combine(root, "xampp", "htdocs", "config.cfg"),
            Path.Combine(root, "htdocs", "config.cfg"),
        };
        return candidates.FirstOrDefault(File.Exists) ?? "";
    }

    private static async Task<NetworkDiagnostic> CheckNetworkAsync(Profile profile, LauncherSettings settings)
    {
        var adapters = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                var hasGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.")) continue;
                    if (adapters.Any(a => a.Ip == ip)) continue;
                    adapters.Add(new NetworkAdapterInfo { Name = ni.Name, Ip = ip, HasGateway = hasGateway });
                }
            }
        }
        catch
        {
            // не удалось получить список интерфейсов
        }
        var primary = adapters.FirstOrDefault(a => a.HasGateway)?.Ip ?? adapters.FirstOrDefault()?.Ip ?? "";

        if (profile.Id == "2025")
        {
            var local2025 = "";
            var extern2025 = "";
            var serverPath2025 = "";
            var cfg2025 = FindPortalConfig(profile.Root);
            if (cfg2025.Length > 0)
            {
                ReadPortalConfig(cfg2025, out local2025, out extern2025, out serverPath2025);
            }
            var serverIp = ReadTextFileTrimmed(Path.Combine(profile.Root, "Redirector", "ServerIP.txt"));
            var redirectorHost = ReadIniValue(Path.Combine(profile.Root, "Redirector", "config.ini"), "ip_host");
            var clientHost = ExtractUrlHost(ReadIniValue(Path.Combine(profile.Root, "Client-Files", "BF-Launcher", "Settings.ini"), "BaseURL"));
            var targets2025 = new List<string>();
            if (serverIp.Length > 0) targets2025.Add(serverIp);
            if (redirectorHost.Length > 0) targets2025.Add(redirectorHost);
            if (clientHost.Length > 0) targets2025.Add(clientHost);
            if (local2025.Length > 0) targets2025.Add(local2025);
            if (extern2025.Length > 0) targets2025.Add(extern2025);
            if (!string.IsNullOrWhiteSpace(settings.DnsDomain) && !string.IsNullOrWhiteSpace(settings.DnsIp)) targets2025.Add(settings.DnsIp.Trim());
            var hasRedirectorDir = Directory.Exists(Path.Combine(profile.Root, "Redirector"));
            var ipMatches2025 = primary.Length > 0 && targets2025.Count > 0 &&
                                targets2025.All(x => string.Equals(x, primary, StringComparison.OrdinalIgnoreCase)) &&
                                (serverIp.Length > 0 || !hasRedirectorDir);
            var pathOk2025 = serverPath2025.Length == 0 || NormalizePath(serverPath2025) == NormalizePath(profile.Root);
            var firewallOk2025 = await CheckFirewallRulesAsync().ConfigureAwait(false);
            return new NetworkDiagnostic
            {
                PrimaryIp = primary,
                Adapters = adapters,
                ConfigLocalIp = serverIp.Length > 0 ? serverIp : local2025,
                ConfigExternIp = redirectorHost.Length > 0 ? redirectorHost : extern2025,
                ServerPath = serverPath2025,
                IpMatches = ipMatches2025,
                ServerPathOk = pathOk2025,
                FirewallRulesOk = firewallOk2025,
            };
        }

        var localIp = "";
        var externIp = "";
        var serverPath = "";
        var cfg = FindPortalConfig(profile.Root);
        if (cfg.Length > 0)
        {
            try
            {
                foreach (var raw in File.ReadAllLines(cfg))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('[')) continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq).Trim();
                    var value = line.Substring(eq + 1).Trim().Trim('"');
                    if (key.Equals("hostIP-localPlayer", StringComparison.OrdinalIgnoreCase)) localIp = value;
                    else if (key.Equals("hostIP-externPlayer", StringComparison.OrdinalIgnoreCase)) externIp = value;
                    else if (key.Equals("serverPath", StringComparison.OrdinalIgnoreCase)) serverPath = value;
                }
            }
            catch
            {
                // config.cfg недоступен для чтения
            }
        }
        var ipMatches = primary.Length > 0 && localIp == primary && externIp == primary;
        var pathOk = serverPath.Length > 0 && NormalizePath(serverPath) == NormalizePath(profile.Root);
        var firewallOk = await CheckFirewallRulesAsync().ConfigureAwait(false);
        return new NetworkDiagnostic
        {
            PrimaryIp = primary,
            Adapters = adapters,
            ConfigLocalIp = localIp,
            ConfigExternIp = externIp,
            ServerPath = serverPath,
            IpMatches = ipMatches,
            ServerPathOk = pathOk,
            FirewallRulesOk = firewallOk,
        };
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\', '/');
        }
        catch
        {
            return path.Trim().Trim('"').TrimEnd('\\', '/');
        }
    }

    private static void ReadPortalConfig(string path, out string localIp, out string externIp, out string serverPath)
    {
        localIp = "";
        externIp = "";
        serverPath = "";
        try
        {
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('[')) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim().Trim('"');
                if (key.Equals("hostIP-localPlayer", StringComparison.OrdinalIgnoreCase)) localIp = value;
                else if (key.Equals("hostIP-externPlayer", StringComparison.OrdinalIgnoreCase)) externIp = value;
                else if (key.Equals("serverPath", StringComparison.OrdinalIgnoreCase)) serverPath = value;
            }
        }
        catch
        {
            // config.cfg недоступен для чтения
        }
    }

    private static string ReadIniValue(string path, string key)
    {
        try
        {
            if (!File.Exists(path)) return "";
            foreach (var raw in File.ReadAllLines(path))
            {
                var m = Regex.Match(raw, @"^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$");
                if (m.Success) return m.Groups[1].Value.Trim();
            }
        }
        catch
        {
        }
        return "";
    }

    private static string ReadTextFileTrimmed(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
        }
        catch
        {
            return "";
        }
    }

    private static string ExtractUrlHost(string url)
    {
        var m = Regex.Match(url ?? "", @"^\s*https?://([^/:\s]+)");
        return m.Success ? m.Groups[1].Value : "";
    }

    private static void BackupOnce(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var backup = path + ".launcher-bak";
            if (!File.Exists(backup)) File.Copy(path, backup, overwrite: false);
        }
        catch
        {
        }
    }

    private static async Task<(bool Ok, string Output)> RunSimpleProcessAsync(string fileName, IEnumerable<string> arguments, int timeoutSeconds)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in arguments) psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi);
            if (process is null) return (false, "process did not start");
            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return (false, "timeout");
            }
            var text = ((await outTask.ConfigureAwait(false)) + " " + (await errTask.ConfigureAwait(false)))
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0);
            var output = string.Join(" ", text);
            if (output.Length > 300) output = output.Substring(0, 300) + "…";
            return (process.ExitCode == 0, output);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static async Task<bool> CheckFirewallRulesAsync()
    {
        var tcp = await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "show", "rule", "name=" + FirewallRuleTcp }, 5).ConfigureAwait(false);
        if (!tcp.Ok) return false;
        var udp = await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "show", "rule", "name=" + FirewallRuleUdp }, 5).ConfigureAwait(false);
        return udp.Ok;
    }

    public static Task<OperationResult> ApplyNetworkFixAsync(Profile profile, LauncherSettings settings)
    {
        var adapters = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                var hasGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.") || adapters.Any(a => a.Ip == ip)) continue;
                    adapters.Add(new NetworkAdapterInfo { Name = ni.Name, Ip = ip, HasGateway = hasGateway });
                }
            }
        }
        catch
        {
        }
        var primary = adapters.FirstOrDefault(a => a.HasGateway)?.Ip ?? adapters.FirstOrDefault()?.Ip ?? "";
        if (primary.Length == 0) return Task.FromResult(OperationResult.Failure("LAN IP not detected"));
        if (profile.Id == "2025") return Task.FromResult(ApplyNetworkFix2025(profile, settings, primary));
        var cfg = FindPortalConfig(profile.Root);
        if (cfg.Length == 0) return Task.FromResult(OperationResult.Failure("config.cfg not found"));
        try
        {
            var backup = cfg + ".launcher-bak";
            if (!File.Exists(backup)) File.Copy(cfg, backup, false);
            var text = File.ReadAllText(cfg);
            text = Regex.Replace(text, @"(?m)^([ \t]*hostIP-localPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + primary);
            text = Regex.Replace(text, @"(?m)^([ \t]*hostIP-externPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + primary);
            text = Regex.Replace(text, @"(?m)^([ \t]*serverPath[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + profile.Root.TrimEnd('\\') + "\\");
            File.WriteAllText(cfg, text, new UTF8Encoding(false));
            settings.HostIp = primary;
            SettingsStore.Save(settings);
            return Task.FromResult(OperationResult.Success(primary));
        }
        catch (Exception ex)
        {
            return Task.FromResult(OperationResult.Failure(ex.Message));
        }
    }

    private static OperationResult ApplyNetworkFix2025(Profile profile, LauncherSettings settings, string primary)
    {
        try
        {
            var changed = new List<string>();
            var cfg = FindPortalConfig(profile.Root);
            if (cfg.Length > 0)
            {
                BackupOnce(cfg);
                var text = File.ReadAllText(cfg);
                var updated = Regex.Replace(text, @"(?m)^([ \t]*hostIP-localPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + primary);
                updated = Regex.Replace(updated, @"(?m)^([ \t]*hostIP-externPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + primary);
                updated = Regex.Replace(updated, @"(?m)^([ \t]*serverPath[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + profile.Root.TrimEnd('\\') + "\\");
                if (!string.Equals(text, updated, StringComparison.Ordinal))
                {
                    File.WriteAllText(cfg, updated, new UTF8Encoding(false));
                    changed.Add("config.cfg");
                }
            }

            var redirectorDir = Path.Combine(profile.Root, "Redirector");
            if (Directory.Exists(redirectorDir))
            {
                var serverIpPath = Path.Combine(redirectorDir, "ServerIP.txt");
                BackupOnce(serverIpPath);
                if (!string.Equals(ReadTextFileTrimmed(serverIpPath), primary, StringComparison.Ordinal))
                {
                    File.WriteAllText(serverIpPath, primary, new UTF8Encoding(false));
                    changed.Add("ServerIP.txt");
                }

                var iniPath = Path.Combine(redirectorDir, "config.ini");
                if (File.Exists(iniPath))
                {
                    var text = File.ReadAllText(iniPath);
                    var updated = Regex.Replace(text, @"(?m)^([ \t]*ip_host[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + primary);
                    if (!string.Equals(text, updated, StringComparison.Ordinal))
                    {
                        BackupOnce(iniPath);
                        File.WriteAllText(iniPath, updated, new UTF8Encoding(false));
                        changed.Add("config.ini");
                    }
                }
            }

            var clientIni = Path.Combine(profile.Root, "Client-Files", "BF-Launcher", "Settings.ini");
            if (File.Exists(clientIni))
            {
                var text = File.ReadAllText(clientIni);
                var updated = Regex.Replace(text, @"(?m)^([ \t]*BaseURL[ \t]*=[ \t]*https?://)([^/:\s\r\n]+)", m => m.Groups[1].Value + primary);
                if (!string.Equals(text, updated, StringComparison.Ordinal))
                {
                    BackupOnce(clientIni);
                    File.WriteAllText(clientIni, updated, new UTF8Encoding(false));
                    changed.Add("Settings.ini");
                }
            }

            if (changed.Count == 0 && cfg.Length == 0 && !Directory.Exists(redirectorDir) && !File.Exists(clientIni))
                return OperationResult.Failure("config files not found");

            settings.HostIp = primary;
            if (!string.IsNullOrWhiteSpace(settings.DnsDomain)) settings.DnsIp = primary;
            SettingsStore.Save(settings);
            return OperationResult.Success(primary);
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
    }

    public static async Task<OperationResult> EnsureFirewallRulesAsync(Profile profile)
    {
        var ports = profile.Services
            .SelectMany(s => s.Ports.Concat(s.RconPorts))
            .Where(p => p > 0)
            .Distinct()
            .OrderBy(p => p)
            .ToList();
        if (ports.Count == 0) return OperationResult.Success("");
        var list = string.Join(",", ports);
        await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "delete", "rule", "name=" + FirewallRuleTcp }, 5).ConfigureAwait(false);
        await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "delete", "rule", "name=" + FirewallRuleUdp }, 5).ConfigureAwait(false);
        var tcp = await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "add", "rule", "name=" + FirewallRuleTcp, "dir=in", "action=allow", "protocol=TCP", "localport=" + list, "profile=any" }, 8).ConfigureAwait(false);
        var udp = await RunSimpleProcessAsync("netsh.exe", new[] { "advfirewall", "firewall", "add", "rule", "name=" + FirewallRuleUdp, "dir=in", "action=allow", "protocol=UDP", "localport=" + list, "profile=any" }, 8).ConfigureAwait(false);
        if (tcp.Ok && udp.Ok) return OperationResult.Success("");
        return OperationResult.Failure("");
    }

    public static async Task<string> FindWindowsServiceNameAsync(int pid)
    {
        if (pid <= 4) return "";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add("(Get-CimInstance Win32_Service -Filter \"ProcessId=" + pid + "\" | Select-Object -First 1 -ExpandProperty Name)");
            using var process = Process.Start(psi);
            if (process is null) return "";
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return "";
            }
            var text = (await stdoutTask.ConfigureAwait(false)).Trim();
            _ = stderrTask;
            return text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        }
        catch
        {
            return "";
        }
    }

    public static async Task<OperationResult> StopForeignMysqlAsync(int pid, string serviceName)
    {
        if (!string.IsNullOrWhiteSpace(serviceName))
            return await StopWindowsServiceAsync(serviceName, pid).ConfigureAwait(false);
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return OperationResult.Success("");
            process.Kill(entireProcessTree: true);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            return process.HasExited ? OperationResult.Success("") : OperationResult.Failure("process is still running");
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
    }

    private static async Task<OperationResult> StopWindowsServiceAsync(string serviceName, int pid)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "sc.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("stop");
            psi.ArgumentList.Add(serviceName);
            using var process = Process.Start(psi);
            var output = "";
            if (process is not null)
            {
                var outTask = process.StandardOutput.ReadToEndAsync();
                var errTask = process.StandardError.ReadToEndAsync();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                try
                {
                    await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    try { process.Kill(true); } catch { }
                }
                var lines = ((await outTask.ConfigureAwait(false)) + "\n" + (await errTask.ConfigureAwait(false)))
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0)
                    .ToList();
                output = string.Join(" ", lines);
            }
            var deadline = DateTime.UtcNow.AddSeconds(12);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    using var p = Process.GetProcessById(pid);
                    if (p.HasExited) return OperationResult.Success(output);
                }
                catch
                {
                    return OperationResult.Success(output);
                }
                await Task.Delay(300).ConfigureAwait(false);
            }
            return OperationResult.Failure(output.Length > 0 ? output : "service is still running");
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
    }

    private static string ReadTail(string path, int maxLines)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            if (length == 0) return "";
            var take = (int)Math.Min(length, 16384);
            stream.Seek(length - take, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            var lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (take < length && lines.Count > 0) lines.RemoveAt(0);
            if (lines.Count > maxLines) lines = lines.Skip(lines.Count - maxLines).ToList();
            return string.Join("\n", lines);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
