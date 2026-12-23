using System.Text.Json;

namespace Launcher.Core;

public sealed class SettingsBackupManifest
{
    public string Id { get; set; } = "";
    public string ServerId { get; set; } = "";
    public string ServerLabel { get; set; } = "";
    public string GameKey { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public List<string> Files { get; set; } = new();
}

public sealed class SettingsBackupInfo
{
    public string Id { get; init; } = "";
    public string Directory { get; init; } = "";
    public DateTime CreatedAt { get; init; }
    public string ServerId { get; init; } = "";
    public string ServerLabel { get; init; } = "";
    public string GameKey { get; init; } = "";
    public string Reason { get; init; } = "";
    public List<string> Files { get; init; } = new();
}

public static class SettingsBackupService
{
    public const string BackupDirName = ".launcher-backups";
    private const int MaxSnapshots = 40;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string BackupRoot(string root) => Path.Combine(root, BackupDirName);

    public static string? CreateSnapshot(string root, ServiceDefinition def, IEnumerable<string> files, string reason)
    {
        var gameKey = def.GameKey;
        return CreateSnapshot(root, def.Id, def.Label, gameKey, files, reason);
    }

    public static string? CreateSnapshot(string root, string serverId, string serverLabel, string gameKey, IEnumerable<string> files, string reason)
    {
        try
        {
            var existing = files
                .Where(File.Exists)
                .Select(p => Path.GetFullPath(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (existing.Count == 0) return null;

            var baseDir = BackupRoot(root);
            Directory.CreateDirectory(baseDir);
            var safeServer = Sanitize(serverId);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var id = stamp;
            var dir = Path.Combine(baseDir, id + "__" + safeServer);
            var n = 2;
            while (Directory.Exists(dir))
            {
                id = stamp + "-" + n;
                dir = Path.Combine(baseDir, id + "__" + safeServer);
                n++;
            }

            var filesDir = Path.Combine(dir, "files");
            Directory.CreateDirectory(filesDir);
            var manifest = new SettingsBackupManifest
            {
                Id = id,
                ServerId = serverId,
                ServerLabel = serverLabel,
                GameKey = gameKey,
                Reason = reason,
                CreatedAt = DateTime.Now,
            };
            var rootFull = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var file in existing)
            {
                var full = Path.GetFullPath(file);
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = Path.GetRelativePath(root, full);
                var dst = Path.Combine(filesDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(full, dst, overwrite: true);
                manifest.Files.Add(rel);
            }
            if (manifest.Files.Count == 0)
            {
                TryDeleteDir(dir);
                return null;
            }
            File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(manifest, Json));
            Prune(baseDir);
            return id;
        }
        catch
        {
            return null;
        }
    }

    public static void DeleteSnapshot(string root, string? snapshotId)
    {
        if (string.IsNullOrWhiteSpace(snapshotId)) return;
        try
        {
            var baseDir = BackupRoot(root);
            if (!Directory.Exists(baseDir)) return;
            foreach (var dir in Directory.GetDirectories(baseDir, snapshotId + "__*"))
                TryDeleteDir(dir);
        }
        catch
        {
        }
    }

    public static List<SettingsBackupInfo> List(string root)
    {
        var result = new List<SettingsBackupInfo>();
        try
        {
            var baseDir = BackupRoot(root);
            if (!Directory.Exists(baseDir)) return result;
            foreach (var dir in Directory.GetDirectories(baseDir))
            {
                var manifestPath = Path.Combine(dir, "manifest.json");
                if (!File.Exists(manifestPath)) continue;
                try
                {
                    var m = JsonSerializer.Deserialize<SettingsBackupManifest>(File.ReadAllText(manifestPath), Json);
                    if (m is null) continue;
                    result.Add(new SettingsBackupInfo
                    {
                        Id = m.Id,
                        Directory = dir,
                        CreatedAt = m.CreatedAt,
                        ServerId = m.ServerId,
                        ServerLabel = m.ServerLabel,
                        GameKey = m.GameKey,
                        Reason = m.Reason,
                        Files = m.Files,
                    });
                }
                catch
                {
                    // повреждённый снимок пропускаем
                }
            }
        }
        catch
        {
        }
        return result.OrderByDescending(s => s.CreatedAt).ToList();
    }

    public static OperationResult Restore(string root, string snapshotId, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var info = List(root).FirstOrDefault(s => string.Equals(s.Id, snapshotId, StringComparison.OrdinalIgnoreCase));
        if (info is null) return OperationResult.Failure(T("backup.err_not_found", snapshotId));
        return Restore(root, info, language);
    }

    public static OperationResult Restore(string root, SettingsBackupInfo info, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            var current = info.Files.Select(rel => Path.Combine(root, rel)).Where(File.Exists).ToList();
            CreateSnapshot(root, info.ServerId, info.ServerLabel, info.GameKey, current, "before-restore");

            var filesDir = Path.Combine(info.Directory, "files");
            var restored = 0;
            foreach (var rel in info.Files)
            {
                var src = Path.Combine(filesDir, rel);
                if (!File.Exists(src)) continue;
                var dst = Path.Combine(root, rel);
                var dir = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(src, dst, overwrite: true);
                restored++;
            }
            if (restored == 0) return OperationResult.Failure(T("backup.err_empty", info.Id));
            return OperationResult.Success(T("backup.restored", restored, info.ServerLabel, info.CreatedAt.ToString("dd.MM.yyyy HH:mm")));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("backup.err_failed", ex.Message));
        }
    }

    public static OperationResult ResetAllToEarliest(string root, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            var infos = List(root);
            if (infos.Count == 0) return OperationResult.Failure(T("reset.no_snapshots"));
            var groups = infos.GroupBy(s => s.ServerId, StringComparer.OrdinalIgnoreCase).ToList();
            var ok = 0;
            var failed = new List<string>();
            foreach (var group in groups)
            {
                var earliest = group.OrderBy(s => s.CreatedAt).First();
                var result = Restore(root, earliest, language);
                if (result.Ok) ok++;
                else failed.Add(earliest.ServerLabel + ": " + result.Message);
            }
            if (failed.Count > 0)
                return OperationResult.Failure(T("reset.done_partial", ok, groups.Count) + " " + string.Join("; ", failed));
            return OperationResult.Success(T("reset.done", ok, groups.Count));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("backup.err_failed", ex.Message));
        }
    }

    private static void Prune(string baseDir)
    {
        try
        {
            var dirs = new DirectoryInfo(baseDir).GetDirectories()
                .Where(d => File.Exists(Path.Combine(d.FullName, "manifest.json")))
                .OrderByDescending(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Skip(MaxSnapshots)
                .ToList();
            foreach (var d in dirs) TryDeleteDir(d.FullName);
        }
        catch
        {
        }
    }

    private static void TryDeleteDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    private static string Sanitize(string value)
    {
        var chars = value.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray();
        var s = new string(chars);
        return s.Length == 0 ? "server" : s;
    }
}
