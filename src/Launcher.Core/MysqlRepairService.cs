using System.Diagnostics;
using System.Text;

namespace Launcher.Core;

public static class MysqlRepairService
{
    private static readonly string[] DefaultDatabases = { "bf", "bfh", "bc2", "mohw", "bf1" };

    private sealed class DbCheckResult
    {
        public bool Checked { get; init; }
        public string Error { get; init; } = "";
        public Dictionary<string, int> Tables { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<OperationResult> RepairAsync(Profile profile, LauncherSettings settings, ServiceManager manager)
    {
        string T(string key, params object[] args) =>
            args.Length == 0 ? Localization.T(settings.Language, key) : Localization.F(settings.Language, key, args);

        var mysqlDef = profile.Services.FirstOrDefault(s => s.Id == "mysql");
        if (mysqlDef is null) return OperationResult.Failure(T("repair.no_mysql"));
        if (!File.Exists(mysqlDef.Executable))
            return OperationResult.Failure(T("repair.mysql_missing", mysqlDef.Executable));

        manager.AddLog(T("repair.start"));

        var statuses = await manager.RefreshAsync().ConfigureAwait(false);
        var status = statuses.FirstOrDefault(s => s.Id == "mysql");
        if (status?.State == ServiceState.Error)
        {
            manager.AddLog(status.Detail);
            return OperationResult.Failure(T("repair.foreign_conflict"));
        }

        var before = await DiagnosticsService.CheckMysqlAsync(profile, settings).ConfigureAwait(false);
        var dbs = ReadRequiredDatabases(profile.Root);
        if (before.PortOpen && before.LoginOk && before.LoginChecked)
        {
            var backup = await BackupDatabasesAsync(profile, settings, mysqlDef, dbs).ConfigureAwait(false);
            if (backup.Ok) manager.AddLog(T("repair.backup_ok", backup.Message));
            else manager.AddLog(T("repair.backup_failed", backup.Message));
        }
        else
        {
            manager.AddLog(T("repair.backup_skipped"));
        }

        var ourRunning = IsOurMysqlProcessRunning(mysqlDef);
        if (!ourRunning)
        {
            foreach (var pidFile in FindPidFiles(profile.Root))
            {
                if (!File.Exists(pidFile)) continue;
                try
                {
                    File.Delete(pidFile);
                    manager.AddLog(T("repair.pid_removed", pidFile));
                }
                catch (Exception ex)
                {
                    manager.AddLog(T("repair.pid_remove_failed", pidFile, ex.Message));
                }
            }
        }

        var changes = new ConfigGenerator(profile.Root, settings).Apply();
        var updated = changes.Count(c => c.Status == "updated");
        manager.AddLog(T("repair.config_checked", updated));
        foreach (var c in changes.Where(c => c.Status == "error"))
            manager.AddLog(T("repair.config_error", c.File, c.Detail));

        var restarted = false;
        if (ourRunning)
        {
            var needRestart = updated > 0 || !before.LoginOk || !before.PortOpen;
            if (needRestart)
            {
                manager.AddLog(T("repair.restarting"));
                var stop = await manager.StopAsync("mysql").ConfigureAwait(false);
                if (!stop.Ok) return OperationResult.Failure(T("repair.stop_failed", stop.Message));
                var start = await manager.StartAsync("mysql").ConfigureAwait(false);
                if (!start.Ok) return OperationResult.Failure(T("repair.start_failed", start.Message));
                restarted = true;
            }
            else
            {
                manager.AddLog(T("repair.already_ok"));
            }
        }
        else
        {
            var start = await manager.StartAsync("mysql").ConfigureAwait(false);
            if (!start.Ok) return OperationResult.Failure(T("repair.start_failed", start.Message));
            restarted = true;
        }

        var after = await DiagnosticsService.CheckMysqlAsync(profile, settings).ConfigureAwait(false);
        if (!after.PortOpen || !after.LoginOk || !after.LoginChecked)
        {
            var detail = after.Message.Length > 0
                ? after.Message
                : !after.PortOpen
                    ? T("diag.mysql_port_closed", after.Port)
                    : !after.LoginChecked
                        ? T("diag.mysql_login_unavailable")
                        : T("diag.mysql_login_failed");
            return OperationResult.Failure(T("repair.login_failed", detail));
        }
        manager.AddLog(T("repair.login_ok"));

        var check = await CheckDatabasesAsync(profile, settings, mysqlDef, dbs).ConfigureAwait(false);
        if (!check.Checked) return OperationResult.Failure(T("repair.db_check_failed", check.Error));

        var missing = new List<string>();
        foreach (var db in dbs)
        {
            if (check.Tables.TryGetValue(db, out var count) && count > 0)
            {
                manager.AddLog(T("repair.db_ok", db, count));
            }
            else
            {
                missing.Add(db);
                manager.AddLog(T("repair.db_missing", db));
            }
        }
        if (missing.Count > 0)
            return OperationResult.Failure(T("repair.done_db_issues", string.Join(", ", missing)));

        return OperationResult.Success(restarted ? T("repair.done") : T("repair.checked_ok"));
    }

    private static List<string> ReadRequiredDatabases(string root)
    {
        var list = new List<string>();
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
                    if (!key.StartsWith("database", StringComparison.OrdinalIgnoreCase)) continue;
                    var value = line.Substring(eq + 1).Trim().Trim('"');
                    if (value.Length > 0 && !list.Contains(value, StringComparer.OrdinalIgnoreCase)) list.Add(value);
                }
                break;
            }
            catch
            {
                // следующий кандидат config.cfg
            }
        }
        if (list.Count == 0) list.AddRange(DefaultDatabases);
        return list;
    }

    private static bool IsOurMysqlProcessRunning(ServiceDefinition mysqlDef)
    {
        try
        {
            var target = Path.GetFullPath(mysqlDef.Executable);
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var name = proc.ProcessName;
                    if (!name.Equals("mysqld", StringComparison.OrdinalIgnoreCase) &&
                        !name.Equals("mariadbd", StringComparison.OrdinalIgnoreCase)) continue;
                    var path = proc.MainModule?.FileName ?? "";
                    if (path.Length > 0 &&
                        string.Equals(Path.GetFullPath(path), target, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch
                {
                    // процесс завершился или недоступен
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
        }
        return false;
    }

    private static List<string> FindPidFiles(string root)
    {
        var files = new List<string>();
        foreach (var rel in new[]
                 {
                     Path.Combine("Xampp", "mysql", "data", "mysql.pid"),
                     Path.Combine("xampp", "mysql", "data", "mysql.pid"),
                 })
        {
            var p = Path.Combine(root, rel);
            if (!files.Contains(p, StringComparer.OrdinalIgnoreCase)) files.Add(p);
        }
        foreach (var iniRel in new[]
                 {
                     Path.Combine("Xampp", "mysql", "bin", "my.ini"),
                     Path.Combine("xampp", "mysql", "bin", "my.ini"),
                 })
        {
            var ini = Path.Combine(root, iniRel);
            if (!File.Exists(ini)) continue;
            try
            {
                foreach (var raw in File.ReadAllLines(ini))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('#') || line.StartsWith(';')) continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq).Trim();
                    if (!key.Equals("datadir", StringComparison.OrdinalIgnoreCase)) continue;
                    var value = line.Substring(eq + 1).Trim().Trim('"').Replace('/', '\\');
                    if (value.Length == 0) continue;
                    var dir = Path.IsPathRooted(value) ? value : Path.Combine(root, "Xampp", "mysql", value);
                    var p = Path.Combine(dir, "mysql.pid");
                    if (!files.Contains(p, StringComparer.OrdinalIgnoreCase)) files.Add(p);
                }
            }
            catch
            {
            }
        }
        return files;
    }

    private static async Task<OperationResult> BackupDatabasesAsync(Profile profile, LauncherSettings settings,
        ServiceDefinition mysqlDef, List<string> dbs)
    {
        var binDir = Path.GetDirectoryName(mysqlDef.Executable) ?? "";
        var dumpExe = Path.Combine(binDir, "mysqldump.exe");
        if (!File.Exists(dumpExe)) return OperationResult.Failure("mysqldump.exe not found");
        var port = mysqlDef.Ports.FirstOrDefault();
        if (port <= 0) port = settings.MySqlPort;
        DiagnosticsService.ReadDbCredentials(profile.Root, out var user, out var password);
        string dir;
        try
        {
            dir = Path.Combine(AppPaths.DataDirectory, "backups");
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
        var file = Path.Combine(dir, "mysql-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".sql");
        var args = new List<string>
        {
            "-h", "127.0.0.1",
            "-P", port.ToString(),
            "-u", user,
            "--password=" + password,
            "--single-transaction",
            "--skip-lock-tables",
            "--result-file=" + file,
            "--databases",
        };
        args.AddRange(dbs);
        var run = await RunCaptureAsync(dumpExe, args, 180).ConfigureAwait(false);
        if (!run.Ok)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
            return OperationResult.Failure(run.Message);
        }
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length == 0) return OperationResult.Failure("empty dump file");
            return OperationResult.Success(file);
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
    }

    private static async Task<DbCheckResult> CheckDatabasesAsync(Profile profile, LauncherSettings settings,
        ServiceDefinition mysqlDef, List<string> dbs)
    {
        var binDir = Path.GetDirectoryName(mysqlDef.Executable) ?? "";
        var mysqlExe = Path.Combine(binDir, "mysql.exe");
        if (!File.Exists(mysqlExe)) return new DbCheckResult { Checked = false, Error = "mysql.exe not found" };
        var port = mysqlDef.Ports.FirstOrDefault();
        if (port <= 0) port = settings.MySqlPort;
        DiagnosticsService.ReadDbCredentials(profile.Root, out var user, out var password);
        var inList = string.Join(",", dbs.Select(db => "'" + db.Replace("'", "''") + "'"));
        var sql = "SELECT table_schema, COUNT(*) FROM information_schema.tables WHERE table_schema IN (" + inList + ") GROUP BY table_schema;";
        var args = new List<string>
        {
            "-h", "127.0.0.1",
            "-P", port.ToString(),
            "-u", user,
            "--password=" + password,
            "--connect-timeout=5",
            "-N", "-B",
            "-e", sql,
        };
        var run = await RunCaptureAsync(mysqlExe, args, 30).ConfigureAwait(false);
        if (!run.Ok) return new DbCheckResult { Checked = false, Error = run.Message };
        var tables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in run.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            var name = parts[0].Trim();
            if (int.TryParse(parts[1].Trim(), out var count)) tables[name] = count;
        }
        return new DbCheckResult { Checked = true, Tables = tables };
    }

    private static async Task<(bool Ok, string Stdout, string Message)> RunCaptureAsync(string fileName,
        IEnumerable<string> arguments, int timeoutSeconds)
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
            if (process is null) return (false, "", "process did not start");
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
                return (false, "", "timeout");
            }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            var lines = (stdout + "\n" + stderr).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.Contains("Using a password", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var message = string.Join(" ", lines);
            if (message.Length > 400) message = message.Substring(0, 400) + "…";
            return (process.ExitCode == 0, stdout, message);
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }
}
