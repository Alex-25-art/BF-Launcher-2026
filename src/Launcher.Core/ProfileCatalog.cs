using System.Text.RegularExpressions;

namespace Launcher.Core;

public static class ProfileCatalog
{
    public static string? GuessRoot(LauncherSettings? settings = null)
    {
        if (settings is not null && !string.IsNullOrWhiteSpace(settings.RootPath) && Directory.Exists(settings.RootPath))
            return settings.RootPath;
        var env = Environment.GetEnvironmentVariable("BF_LAUNCHER_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) return env;

        var candidates = new List<string>();
        var baseDir = AppContext.BaseDirectory;
        // Портативная сборка может лежать прямо в папке BF-Portable или рядом с ней.
        foreach (var rel in new[] { ".", "..", "..\\..", "..\\..\\.." })
        {
            try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, rel))); } catch { }
        }
        var productSuffix = LauncherProduct.Suffix;
        var suffixCandidates = productSuffix is "2026" or "2025"
            ? new[] { productSuffix.Length == 4 ? $@"C:\BF-Portable{productSuffix}" : "", $@"D:\BF-Portable{productSuffix}" }
            : new[] { @"C:\BF-Portable2026", @"D:\BF-Portable2026", @"C:\BF-Portable2025", @"D:\BF-Portable2025" };
        candidates.AddRange(suffixCandidates.Where(c => !string.IsNullOrWhiteSpace(c)));
        candidates.AddRange(new[]
        {
            @"C:\BF-Portable", @"D:\BF-Portable",
        });
        foreach (var rel in new[]
                 {
                     "..\\BF-Portable", "..\\..\\BF-Portable", "..\\..\\..\\BF-Portable",
                 })
        {
            try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, rel))); } catch { }
        }
        // Специализированная сборка 2026/2025 ищет только свой профиль рядом с ней.
        if (productSuffix is "2026" or "2025")
        {
            foreach (var rel in new[] { "..\\BF-Portable" + productSuffix, "..\\..\\BF-Portable" + productSuffix, "..\\..\\..\\BF-Portable" + productSuffix })
            {
                try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, rel))); } catch { }
            }
        }
        foreach (var c in candidates)
        {
            if (Directory.Exists(c) && DetectId(c) != "unknown") return c;
        }
        return null;
    }

    public static string DetectId(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return "unknown";
        if (File.Exists(Path.Combine(root, "BF3-EMU", "BlazeServer3.exe")) ||
            File.Exists(Path.Combine(root, "Redirector", "gosredirector.ea.com.exe")) ||
            Directory.Exists(Path.Combine(root, "BF3-EMU")) ||
            Directory.Exists(Path.Combine(root, "Redirector"))) return "2025";
        if (Directory.Exists(Path.Combine(root, "Battlefield_4_Server")) && Directory.Exists(Path.Combine(root, "Xampp", "htdocs"))) return "2026";
        return "unknown";
    }

    public static Profile? Detect(string? root, LauncherSettings settings)
    {
        var resolved = string.IsNullOrWhiteSpace(root) ? GuessRoot(settings) : root.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(resolved) || !Directory.Exists(resolved)) return null;
        var id = settings.ProfileId is "2026" or "2025" ? settings.ProfileId : DetectId(resolved);
        return id switch
        {
            "2026" => Build2026(resolved, settings),
            "2025" => Build2025(resolved, settings),
            _ => null,
        };
    }

    public static Profile Build2026(string root, LauncherSettings settings)
    {
        var xampp = Path.Combine(root, "Xampp");
        var mysqlDir = Path.Combine(xampp, "mysql");
        var apacheDir = Path.Combine(xampp, "apache");
        var lang = settings.Language;
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(lang, key) : Localization.F(lang, key, args);

        var list = new List<ServiceDefinition>
        {
            new()
            {
                Id = "mysql",
                Label = T("svc.mysql.label"),
                Description = T("svc.mysql.desc2026", settings.MySqlPort),
                Executable = Path.Combine(mysqlDir, "bin", "mysqld.exe"),
                Arguments = "--defaults-file=\"" + Path.Combine(mysqlDir, "bin", "my.ini") + "\" --standalone",
                WorkingDirectory = xampp,
                Ports = new[] { settings.MySqlPort },
                WaitSeconds = 40,
                Order = 10,
                StopKind = StopKind.MySqlAdmin,
                StopHelper = Path.Combine(mysqlDir, "bin", "mysqladmin.exe"),
                StopArguments = "-u root --protocol=tcp --port=" + settings.MySqlPort + " shutdown",
                Badge = "SQL",
                BadgeColor = "#3fb27f",
            },
            new()
            {
                Id = "apache",
                Label = T("svc.apache.label"),
                Description = T("svc.apache.desc2026"),
                Executable = Path.Combine(apacheDir, "bin", "httpd.exe"),
                Arguments = "-d \"" + apacheDir + "\"",
                WorkingDirectory = xampp,
                Ports = new[] { 80, 443 },
                WaitSeconds = 30,
                Order = 20,
                StopKind = StopKind.ApacheShutdown,
                StopHelper = Path.Combine(apacheDir, "bin", "httpd.exe"),
                StopArguments = "-k shutdown -d \"" + apacheDir + "\"",
                Badge = "WEB",
                BadgeColor = "#e2673c",
            },
            new()
            {
                Id = "blaze",
                Label = "BlazeServer",
                Description = T("svc.blaze.desc"),
                Executable = Path.Combine(root, "blazeserver", "BlazeServerU.exe"),
                WorkingDirectory = Path.Combine(root, "blazeserver"),
                Ports = new[] { 10080, 10081, 42127 },
                WaitSeconds = 30,
                Order = 30,
                Badge = "BLZ",
                BadgeColor = "#8d6fe8",
            },
            new()
            {
                Id = "bc2-emu",
                Label = T("svc.bc2emu.label"),
                Description = T("svc.bc2emu.desc"),
                Executable = Path.Combine(root, "BFBC2-EMU", "mase_bc2.exe"),
                WorkingDirectory = Path.Combine(root, "BFBC2-EMU"),
                Ports = new[] { 19021, 19026, 18390, 18395, 9946 },
                WaitSeconds = 20,
                Order = 35,
                Required = false,
                Badge = "BC2E",
                BadgeColor = "#d08a3e",
            },
        };

        AddGameServers(list, root, settings, "Battlefield_4_Server", "bf4", "BF4", "BF4", "#4d9bf5", "!StartServer*.bat", 40);
        AddGameServers(list, root, settings, "Battlefield_3_Server", "bf3", "BF3", "BF3", "#e2a13c", "_StartServer*.bat", 50);
        AddGameServers(list, root, settings, "Battlefield_BFH_Server", "bfh", "BFH", "BFH", "#8d6fe8", "!StartServer*.bat", 60);
        AddGameServers(list, root, settings, "Battlefield_bc2_Server", "bc2", "BC2", "BC2", "#d08a3e", "BFBC2*.bat", 70);
        AddBotServers(list, root, settings);

        var clientDir = Path.Combine(root, "client files", "bf4");
        list.Add(new ServiceDefinition
        {
            Id = "client",
            Label = T("svc.client.label"),
            Description = T("svc.client.desc"),
            Executable = Path.Combine(clientDir, "BFUlauncher.exe"),
            WorkingDirectory = clientDir,
            WaitSeconds = 5,
            Order = 90,
            Required = false,
            AutoStart = false,
            Badge = "CLT",
            BadgeColor = "#9aa7b8",
        });

        return new Profile
        {
            Id = "2026",
            Title = "BF-Portable 2026 (BF4 + Battlelog)",
            Root = root,
            PortalUrl = settings.PortalUrl,
            Services = list.OrderBy(s => s.Order).ToList(),
        };
    }

    public static Profile Build2025(string root, LauncherSettings settings)
    {
        var xampp = Path.Combine(root, "xampp");
        var mysqlDir = Path.Combine(xampp, "mysql");
        var apacheDir = Path.Combine(xampp, "apache");
        var lang = settings.Language;
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(lang, key) : Localization.F(lang, key, args);

        var dnsDomain = (settings.DnsDomain ?? "").Trim();
        var dnsIp = (settings.DnsIp ?? "").Trim();
        if (dnsIp.Length == 0) dnsIp = ReadServerIp(root);
        var dnsLines = dnsDomain.Length > 0 && dnsIp.Length > 0 ? new[] { dnsDomain, dnsIp } : Array.Empty<string>();

        var list = new List<ServiceDefinition>
        {
            new()
            {
                Id = "dns",
                Label = "LAN DNS",
                Description = T("svc.dns.desc"),
                Executable = Path.Combine(root, "DNS", "DnsServer.exe"),
                WorkingDirectory = Path.Combine(root, "DNS"),
                WaitSeconds = 3,
                Order = 5,
                Required = false,
                AutoStart = false,
                Badge = "DNS",
                BadgeColor = "#d08a3e",
                RequiresInput = true,
                InputLines = dnsLines,
                StopInputLine = "exit",
            },
            new()
            {
                Id = "redirector",
                Label = "Redirector",
                Description = T("svc.redirector.desc"),
                Executable = Path.Combine(root, "Redirector", "gosredirector.ea.com.exe"),
                Arguments = "/console",
                WorkingDirectory = Path.Combine(root, "Redirector"),
                WaitSeconds = 6,
                Order = 20,
                Badge = "RDR",
                BadgeColor = "#4d9bf5",
            },
            new()
            {
                Id = "mysql",
                Label = T("svc.mysql.label"),
                Description = T("svc.mysql.desc2025", settings.MySqlPort),
                Executable = Path.Combine(mysqlDir, "bin", "mysqld.exe"),
                Arguments = "--defaults-file=\"" + Path.Combine(mysqlDir, "bin", "my.ini") + "\" --standalone",
                WorkingDirectory = xampp,
                Ports = new[] { settings.MySqlPort },
                WaitSeconds = 40,
                Order = 30,
                StopKind = StopKind.MySqlAdmin,
                StopHelper = Path.Combine(mysqlDir, "bin", "mysqladmin.exe"),
                StopArguments = "-u root --protocol=tcp --port=" + settings.MySqlPort + " shutdown",
                Badge = "SQL",
                BadgeColor = "#3fb27f",
            },
            new()
            {
                Id = "apache",
                Label = T("svc.apache.label"),
                Description = T("svc.apache.desc2025"),
                Executable = Path.Combine(apacheDir, "bin", "httpd.exe"),
                Arguments = "-d \"" + apacheDir + "\"",
                WorkingDirectory = xampp,
                Ports = new[] { 80, 443 },
                WaitSeconds = 30,
                Order = 40,
                StopKind = StopKind.ApacheShutdown,
                StopHelper = Path.Combine(apacheDir, "bin", "httpd.exe"),
                StopArguments = "-k shutdown -d \"" + apacheDir + "\"",
                Badge = "WEB",
                BadgeColor = "#e2673c",
            },
        };

        var blazePort = ReadKeyValueInt(Path.Combine(root, "BF3-EMU", "conf", "conf.txt"), "BF3_ServerPort", 42128);
        list.Add(new ServiceDefinition
        {
            Id = "blaze3",
            Label = T("svc.blaze3.label"),
            Description = T("svc.blaze3.desc", blazePort),
            Executable = Path.Combine(root, "BF3-EMU", "BlazeServer3.exe"),
            WorkingDirectory = Path.Combine(root, "BF3-EMU"),
            Ports = new[] { blazePort },
            WaitSeconds = 30,
            Order = 50,
            Badge = "BLZ",
            BadgeColor = "#8d6fe8",
        });

        var blaze4Port = ReadKeyValueInt(Path.Combine(root, "BF4-EMU", "conf", "conf.txt"), "ServerPort", 42130);
        if (Directory.Exists(Path.Combine(root, "BF4-EMU")))
            list.Add(new ServiceDefinition
            {
                Id = "blaze4",
                Label = T("svc.blaze4.label"),
                Description = T("svc.blaze4.desc", blaze4Port),
                Executable = Path.Combine(root, "BF4-EMU", "BlazeServer4.exe"),
                WorkingDirectory = Path.Combine(root, "BF4-EMU"),
                Ports = new[] { blaze4Port },
                WaitSeconds = 30,
                Order = 52,
                Badge = "BLZ",
                BadgeColor = "#4d9bf5",
            });

        var blazehPort = ReadKeyValueInt(Path.Combine(root, "BFH-EMU", "conf", "conf.txt"), "ClientPort", 10082);
        if (Directory.Exists(Path.Combine(root, "BFH-EMU")))
            list.Add(new ServiceDefinition
            {
                Id = "blazeh",
                Label = T("svc.blazeh.label"),
                Description = T("svc.blazeh.desc", blazehPort),
                Executable = Path.Combine(root, "BFH-EMU", "BlazeServerH.exe"),
                WorkingDirectory = Path.Combine(root, "BFH-EMU"),
                Ports = new[] { blazehPort },
                WaitSeconds = 30,
                Order = 54,
                Badge = "BLZ",
                BadgeColor = "#8d6fe8",
            });

        var blazemPort = ReadKeyValueInt(Path.Combine(root, "MOHW-EMU", "conf", "conf.txt"), "ServerPort", 42138);
        if (Directory.Exists(Path.Combine(root, "MOHW-EMU")))
            list.Add(new ServiceDefinition
            {
                Id = "blazem",
                Label = T("svc.blazem.label"),
                Description = T("svc.blazem.desc", blazemPort),
                Executable = Path.Combine(root, "MOHW-EMU", "BlazeServerM.exe"),
                WorkingDirectory = Path.Combine(root, "MOHW-EMU"),
                Ports = new[] { blazemPort },
                WaitSeconds = 30,
                Order = 56,
                Badge = "BLZ",
                BadgeColor = "#d08a3e",
            });

        if (File.Exists(Path.Combine(root, "BFBC2-EMU", "mase_bc2.exe")))
            list.Add(new ServiceDefinition
            {
                Id = "bc2-emu",
                Label = T("svc.bc2emu.label"),
                Description = T("svc.bc2emu.desc"),
                Executable = Path.Combine(root, "BFBC2-EMU", "mase_bc2.exe"),
                WorkingDirectory = Path.Combine(root, "BFBC2-EMU"),
                Ports = new[] { 19021, 19026, 18390, 18395, 9946 },
                WaitSeconds = 20,
                Order = 58,
                Required = false,
                Badge = "BC2E",
                BadgeColor = "#d08a3e",
            });

        AddGameServers(list, root, settings, "Battlefield_4_Server", "bf4", "BF4", "BF4", "#4d9bf5", "!StartServer*.bat", 60);
        AddGameServers(list, root, settings, "Battlefield_3_Server", "bf3", "BF3", "BF3", "#e2a13c", "_StartServer*.bat", 70);
        AddGameServers(list, root, settings, "Battlefield_BFH_Server", "bfh", "BFH", "BFH", "#8d6fe8", "!StartServer*.bat", 80);
        AddGameServers(list, root, settings, "Battlefield_bc2_Server", "bc2", "BC2", "BC2", "#d08a3e", "BFBC2*.bat", 90);
        AddGameServers(list, root, settings, "Mohw_server", "mohw", "MOHW", "MOHW", "#9aa7b8", "!StartServer*.bat", 100);
        AddBotServers(list, root, settings);

        var clientDir = Path.Combine(root, "Client-Files", "BF-Launcher");
        list.Add(new ServiceDefinition
        {
            Id = "client",
            Label = "BF Launcher",
            Description = T("svc.client2025.desc"),
            Executable = Path.Combine(clientDir, "BF Launcher.exe"),
            WorkingDirectory = clientDir,
            WaitSeconds = 5,
            Order = 110,
            Required = false,
            AutoStart = false,
            Badge = "CLT",
            BadgeColor = "#9aa7b8",
        });

        return new Profile
        {
            Id = "2025",
            Title = "BF-Portable 2025 (BF4/BF3/Hardline/BC2/MOHW)",
            Root = root,
            PortalUrl = settings.PortalUrl,
            Services = list.OrderBy(s => s.Order).ToList(),
        };
    }

    private static void AddBotServers(List<ServiceDefinition> list, string root, LauncherSettings settings)
    {
        // Вкладка «Серверы с ботами» — по одному серверу на игру. Это отдельные сервисы (не Selectable),
        // они копируют аргументы и порты базового сервера игры и стартуют с ботами (мод/флаги).
        var lang = settings.Language;
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(lang, key) : Localization.F(lang, key, args);

        var botSpecs = new (string Game, string Dir, string Badge, string Color, string LabelKey, string DescKey, int Order)[]
        {
            ("bc2", "Battlefield_bc2_Server", "BC2", "#d08a3e", "svc.bot.bc2.label", "svc.bot.bc2.desc", 95),
            ("bf3", "Battlefield_3_Server", "BF3", "#e2a13c", "svc.bot.bf3.label", "svc.bot.bf3.desc", 96),
            ("bf4", "Battlefield_4_Server", "BF4", "#4d9bf5", "svc.bot.bf4.label", "svc.bot.bf4.desc", 97),
            ("bfh", "Battlefield_BFH_Server", "BFH", "#8d6fe8", "svc.bot.bfh.label", "svc.bot.bfh.desc", 98),
        };

        foreach (var spec in botSpecs)
        {
            var baseDef = list.FirstOrDefault(s => string.Equals(s.GameKey, spec.Game, StringComparison.OrdinalIgnoreCase) && s.Id == spec.Game + "-1");
            if (baseDef is null) continue;
            var serverDir = Path.Combine(root, spec.Dir);
            if (!Directory.Exists(serverDir)) continue;

            // Флаги псевдо-игроков движка Frostbite (как в Start-Thugbot для BFH):
            // движок сам создаёт ботов-игроков, а мод-аддоны (Thugbot / AltBotMod / BotMod / Phoenix)
            // дают им ИИ. Для BF4/BF3/BC2 флаги тоже поддерживаются движком.
            var bots = 30;
            if (spec.Game == "bfh")
            {
                var marker = Path.Combine(serverDir, "instance_bots.txt");
                if (File.Exists(marker) && int.TryParse(File.ReadAllText(marker).Trim(), out var saved) && saved > 0) bots = saved;
            }
            var pseudo = $" -PseudoPlayer.SpawnCount {bots} -PseudoPlayer.SetOnlineId true -PseudoPlayer.SuicideRate -1" +
                         " -PseudoPlayer.ReconnectRate -1 -PseudoPlayer.UpdateInput true -PseudoPlayer.KillRate -1" +
                         " -PseudoPlayer.DamageRate -1 -PseudoPlayer.ScoreRate -1";
            var id = spec.Game + "-bots";
            var label = T(spec.LabelKey);
            var extra = baseDef.Ports.Length > 0 ? baseDef.Ports : Array.Empty<int>();
            // Отличительный флаг в командной строке бот-сервера, чтобы FindOwnedProcess (BC2 — по процессу, без портов)
            // отличал бот-сервер от обычного, а Probe-статусы не путались (иначе остановка ботов «роняет» обычный сервер).
            // BFH уже отличается через PseudoPlayer-флаги и маркер-файл, ему лишний неизвестный аргумент не нужен.
            var markerArg = spec.Game == "bfh" ? "" : " -BotAttached 1";
            // Мод выбирается из реестра Bots\*\mod.json (BotModCatalog). Если манифестов нет — старая схема.
            var botMod = BotModCatalog.Resolve(root, settings, spec.Game);
            // BF3/BF4: мод ставится как xinput9_1_0.dll-лоадер в папку сервера и грузится любым процессом оттуда.
            // Чтобы обычный сервер не получал ботов, лаунчер переключает лоадер перед стартом:
            //   обычный → оригинал (xinput9_1_0_orig.dll), бот-сервис → бот-лоадер.
            var loaderFile = "";
            var loaderOrig = "";
            var loaderStash = "";
            if (spec.Game is "bf3" or "bf4")
            {
                loaderFile = !string.IsNullOrWhiteSpace(botMod?.LoaderFile) ? botMod!.LoaderFile : "xinput9_1_0.dll";
                var stem = Path.GetFileNameWithoutExtension(loaderFile);
                var ext = Path.GetExtension(loaderFile);
                loaderOrig = stem + "_orig" + ext;
                loaderStash = loaderFile + ".botmv";
            }
            var attachExe = "";
            var attachStart = "--start";
            var attachStop = "--stop";
            if (spec.Game == "bc2")
            {
                attachExe = !string.IsNullOrWhiteSpace(botMod?.AttachExe)
                    ? botMod!.AttachExe
                    : Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1", "bin", "PhoenixAttach.exe");
                if (!string.IsNullOrWhiteSpace(botMod?.AttachStartArgs)) attachStart = botMod!.AttachStartArgs;
                if (!string.IsNullOrWhiteSpace(botMod?.AttachStopArgs)) attachStop = botMod!.AttachStopArgs;
            }
            list.Add(new ServiceDefinition
            {
                Id = id,
                Label = label,
                Description = T(spec.DescKey),
                Executable = baseDef.Executable,
                Arguments = baseDef.Arguments + (spec.Game == "bfh" ? pseudo : "") + " " + markerArg,
                WorkingDirectory = baseDef.WorkingDirectory,
                Ports = extra,
                RconPorts = baseDef.RconPorts,
                WaitSeconds = baseDef.WaitSeconds,
                Required = false,
                AutoStart = false,
                Selectable = false,
                Order = spec.Order,
                Badge = spec.Badge,
                BadgeColor = spec.Color,
                GameKey = spec.Game,
                InstanceFolder = baseDef.InstanceFolder,
                BatPath = baseDef.BatPath,
                RconHost = baseDef.RconHost,
                RconPort = baseDef.RconPort,
                RconPassword = baseDef.RconPassword,
                IsBotServer = true,
                BotMarkerArg = markerArg,
                BotLoaderFile = loaderFile,
                BotLoaderOrigFile = loaderOrig,
                BotLoaderStashFile = loaderStash,
                BotMod = botMod,
                BotAttachExe = attachExe,
                BotAttachStartArgs = attachStart,
                BotAttachStopArgs = attachStop,
            });
        }
    }

    private static void AddGameServers(List<ServiceDefinition> list, string root, LauncherSettings settings,
        string dir, string prefix, string game, string badge, string color, string pattern, int orderBase)
    {
        var lang = settings.Language;
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(lang, key) : Localization.F(lang, key, args);
        var serverDir = Path.Combine(root, dir);
        if (!Directory.Exists(serverDir)) return;
        var bats = Directory.GetFiles(serverDir, pattern)
            .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith("-Bots", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var parsedItems = new List<(string Bat, BatLaunch Parsed, int Index)>();
        foreach (var bat in bats)
        {
            var parsed = BatLauncher.Parse(bat);
            if (parsed is null) continue;
            parsedItems.Add((bat, parsed, parsedItems.Count + 1));
        }
        var duplicateNames = parsedItems
            .GroupBy(x => x.Parsed.ServerName ?? "", StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var item in parsedItems)
        {
            var bat = item.Bat;
            var parsed = item.Parsed;
            var index = item.Index;
            string num;
            if (prefix == "bc2")
            {
                var rest = Path.GetFileNameWithoutExtension(bat);
                if (rest.StartsWith("BFBC2", StringComparison.OrdinalIgnoreCase)) rest = rest.Substring(5).TrimStart('_');
                num = Regex.IsMatch(rest, @"^\d+$") ? rest : "";
            }
            else
            {
                num = Regex.Match(Path.GetFileNameWithoutExtension(bat), @"(\d+)$").Groups[1].Value;
            }
            var id = prefix + "-" + (string.IsNullOrEmpty(num) ? "1" : num);
            var instanceName = FindInstanceFolder(serverDir, parsed.InstancePathHint, index);
            var extra = new List<int>();
            if (parsed.GamePort > 0) extra.Add(parsed.GamePort);
            if (parsed.RemoteAdminPort > 0) extra.Add(parsed.RemoteAdminPort);
            if (prefix == "bc2" && !string.IsNullOrEmpty(instanceName))
            {
                var ini = BatLauncher.ReadIniFile(Path.Combine(serverDir, instanceName, "ServerOptions.ini"));
                if (ini.TryGetValue("RemoteAdminPort", out var rp) && int.TryParse(rp, out var rport) && rport > 0) extra.Add(rport);
            }

            // BC2 не открывает игровой порт (он только для EA-мастера), а RCON слушает на адресе инстанса, поэтому
            // готовность BC2 проверяем по процессу, а не по TCP-порту
            var checkByPort = prefix != "bc2";
            var baseName = string.IsNullOrWhiteSpace(parsed.ServerName) ? game + " Server " + index : parsed.ServerName;
            var label = duplicateNames.Contains(parsed.ServerName ?? "") ? baseName + " #" + index : baseName;
            // BF3/BF4: мод-лоадер (xinput9_1_0.dll) в папке сервера грузится любым процессом оттуда.
            // Обычный сервер запускаем с оригиналом, чтобы боты не появлялись; бот-сервис — с бот-лоадером.
            var loaderFile = prefix is "bf3" or "bf4" ? "xinput9_1_0.dll" : "";
            var loaderOrig = prefix is "bf3" or "bf4" ? "xinput9_1_0_orig.dll" : "";
            var loaderStash = prefix is "bf3" or "bf4" ? "xinput9_1_0.dll.botmv" : "";
            list.Add(new ServiceDefinition
            {
                Id = id,
                Label = label,
                Description = T("svc.game.desc", game, parsed.GamePort) + (parsed.RemoteAdminPort > 0 ? T("svc.game.rcon", parsed.RemoteAdminPort) : ""),
                Executable = Path.Combine(serverDir, parsed.Executable),
                Arguments = parsed.Arguments,
                WorkingDirectory = serverDir,
                Ports = checkByPort ? extra.Distinct().ToArray() : Array.Empty<int>(),
                RconPorts = checkByPort ? Array.Empty<int>() : extra.Distinct().ToArray(),
                WaitSeconds = 45,
                Order = orderBase + index,
                Required = false,
                AutoStart = true,
                Selectable = true,
                Badge = badge,
                BadgeColor = color,
                GameKey = prefix,
                InstanceFolder = instanceName,
                BatPath = bat,
                RconHost = string.IsNullOrWhiteSpace(parsed.RemoteAdminHost) ? "127.0.0.1" : parsed.RemoteAdminHost,
                RconPort = parsed.RemoteAdminPort,
                RconPassword = parsed.AdminPassword,
                BotLoaderFile = loaderFile,
                BotLoaderOrigFile = loaderOrig,
                BotLoaderStashFile = loaderStash,
            });
        }
    }

    private static string FindInstanceFolder(string serverDir, string? hint, int index)
    {
        if (!string.IsNullOrWhiteSpace(hint))
        {
            var trimmed = hint.Trim().Trim('"').TrimEnd('/', '\\');
            var relative = trimmed;
            try
            {
                if (Path.IsPathRooted(trimmed))
                {
                    var full = Path.GetFullPath(trimmed);
                    var serverFull = Path.GetFullPath(serverDir).TrimEnd('\\', '/');
                    if (full.StartsWith(serverFull + "\\", StringComparison.OrdinalIgnoreCase) || full.StartsWith(serverFull + "/", StringComparison.OrdinalIgnoreCase))
                        relative = full.Substring(serverFull.Length).TrimStart('\\', '/');
                }
            }
            catch
            {
            }
            if (relative.Length > 0 && Directory.Exists(Path.Combine(serverDir, relative))) return relative.Replace('/', '\\');
        }
        var byIndex = index <= 1 ? "Instance" : "Instance" + index;
        if (Directory.Exists(Path.Combine(serverDir, byIndex))) return byIndex;
        return Directory.GetDirectories(serverDir, "Instance*").Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "";
    }

    private static string ReadServerIp(string root)
    {
        try
        {
            var path = Path.Combine(root, "Redirector", "ServerIP.txt");
            return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
        }
        catch
        {
            return "";
        }
    }

    private static int ReadKeyValueInt(string path, string key, int fallback)
    {
        try
        {
            if (!File.Exists(path)) return fallback;
            foreach (var line in File.ReadAllLines(path))
            {
                var m = Regex.Match(line, @"^\s*" + Regex.Escape(key) + @"\s*=\s*(.+?)\s*$");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var value) && value > 0) return value;
            }
        }
        catch { }
        return fallback;
    }
}

internal sealed class BatLaunch
{
    public string Executable { get; init; } = "";
    public string Arguments { get; init; } = "";
    public string ServerName { get; init; } = "";
    public string InstancePathHint { get; init; } = "";
    public int GamePort { get; init; }
    public int RemoteAdminPort { get; init; }
    public string RemoteAdminHost { get; init; } = "127.0.0.1";
    public string AdminPassword { get; init; } = "";
}

internal static class BatLauncher
{
    internal static Dictionary<string, string> ReadIniFile(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(path)) return result;
            foreach (var line in File.ReadAllLines(path))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith('[') || trimmed.StartsWith(';') || trimmed.StartsWith('#')) continue;
                var eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                result[trimmed.Substring(0, eq).Trim()] = trimmed.Substring(eq + 1).Trim();
            }
        }
        catch { }
        return result;
    }

    public static BatLaunch? Parse(string batPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(batPath)!;
            var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["~dp0"] = dir + "\\" };
            string? startLine = null;
            foreach (var raw in File.ReadAllLines(batPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("::", StringComparison.Ordinal)) continue;
                if (line.StartsWith("rem ", StringComparison.OrdinalIgnoreCase)) continue;
                var m = Regex.Match(line, @"^(?i)set\s+""?([A-Za-z0-9_]+)=(.*?)""?$");
                if (m.Success)
                {
                    vars[m.Groups[1].Value] = m.Groups[2].Value;
                    continue;
                }
                if (Regex.IsMatch(line, @"^(?i)start\s+")) startLine = line;
            }
            if (startLine is null) return null;

            string Expand(string s)
            {
                for (var i = 0; i < 4; i++)
                {
                    s = Regex.Replace(s, @"%~dp0", dir + "\\", RegexOptions.IgnoreCase);
                    s = Regex.Replace(s, @"%([A-Za-z0-9_]+)%", m => vars.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);
                }
                return s;
            }

            var cmd = Regex.Replace(startLine, @"^(?i)start\s+", "").Trim();
            // У start могут быть ключи запуска (/min, /wait, /b, ...) и заголовок окна в кавычках.
            while (true)
            {
                var option = Regex.Match(cmd, @"^(/[A-Za-z]+|""[^""]*"")\s+");
                if (!option.Success) break;
                cmd = cmd.Substring(option.Length).TrimStart();
            }
            cmd = Expand(cmd);
            string exe;
            string args;
            if (cmd.StartsWith('"'))
            {
                var end = cmd.IndexOf('"', 1);
                if (end < 0) return null;
                exe = cmd.Substring(1, end - 1);
                args = cmd.Substring(end + 1).Trim();
            }
            else
            {
                var sp = cmd.IndexOf(' ');
                exe = sp < 0 ? cmd : cmd.Substring(0, sp);
                args = sp < 0 ? "" : cmd.Substring(sp + 1).Trim();
            }

            var gamePort = ParsePortValue(vars.TryGetValue("GAMEPORT", out var gp) ? gp : null);
            var rcon = ParsePortValue(vars.TryGetValue("REMOTEADMINPORT", out var rp) ? rp : null);
            var rconHost = ParsePortHost(vars.TryGetValue("REMOTEADMINPORT", out var rph) ? rph : null);
            vars.TryGetValue("SERVERNAME", out var name);
            vars.TryGetValue("ADMINPASSWORD", out var adminPassword);

            // BC2-формат: параметры прямо в командной строке (-port/-RemoteAdminPort), а имя сервера — в ServerOptions.ini
            var hint = "";
            var portMatch = Regex.Match(args, @"(?:^|\s)-port\s+(\d+)", RegexOptions.IgnoreCase);
            if (portMatch.Success) int.TryParse(portMatch.Groups[1].Value, out gamePort);
            var rpcMatch = Regex.Match(args, @"(?:^|\s)-(?:RemoteAdminPort|rconport)\s+(""?[^\s""]+""?)", RegexOptions.IgnoreCase);
            if (rpcMatch.Success)
            {
                var parsedPort = ParsePortValue(rpcMatch.Groups[1].Value);
                if (parsedPort > 0) rcon = parsedPort;
            }
            var instMatch = Regex.Match(args, @"-serverInstancePath\s+""?([^""]+)""?", RegexOptions.IgnoreCase);
            if (instMatch.Success) hint = instMatch.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(hint) && vars.TryGetValue("INSTANCEDIRECTORY", out var instDir) && !string.IsNullOrWhiteSpace(instDir))
            {
                hint = Expand(instDir).Trim().Trim('"');
            }
            if (string.IsNullOrWhiteSpace(name) && hint.Length > 0)
            {
                var ini = ReadIniFile(Path.Combine(dir, hint.TrimEnd('/', '\\'), "ServerOptions.ini"));
                if (ini.TryGetValue("Name", out var iniName)) name = iniName;
            }

            // В некоторых .bat (BC2) после последнего аргумента висит лишняя кавычка.
            // Убираем её, чтобы при добавлении флагов (например, -BotAttached 1) она не «съедала» следующий аргумент.
            if (args.Count(c => c == '"') % 2 == 1)
            {
                var lastQuote = args.LastIndexOf('"');
                args = args.Remove(lastQuote, 1).TrimEnd();
            }

            return new BatLaunch
            {
                Executable = exe.Trim('"'),
                Arguments = args,
                ServerName = name ?? "",
                InstancePathHint = hint,
                GamePort = gamePort,
                RemoteAdminPort = rcon,
                RemoteAdminHost = rconHost,
                AdminPassword = (adminPassword ?? "").Trim().Trim('"'),
            };
        }
        catch
        {
            return null;
        }
    }

    private static string ParsePortHost(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "127.0.0.1";
        var value = raw.Trim().Trim('"');
        var colon = value.LastIndexOf(':');
        if (colon <= 0) return "127.0.0.1";
        var host = value.Substring(0, colon).Trim();
        return host.Length == 0 || host == "0.0.0.0" ? "127.0.0.1" : host;
    }

    private static int ParsePortValue(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        var value = raw.Trim().Trim('"');
        var colon = value.LastIndexOf(':');
        if (colon >= 0) value = value.Substring(colon + 1);
        return int.TryParse(value, out var port) && port > 0 && port <= 65535 ? port : 0;
    }
}
