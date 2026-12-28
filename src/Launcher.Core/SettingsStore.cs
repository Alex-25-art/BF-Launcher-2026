using System.Text.Json;

namespace Launcher.Core;

public static class AppPaths
{
    public static string DataDirectory
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BF-Launcher" + LauncherProduct.DataDirectorySuffix);
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string LogFile => Path.Combine(DataDirectory, "launcher.log");
    public static string PortalProfileDirectory => Path.Combine(DataDirectory, "portal-window");
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static LauncherSettings Load()
    {
        var path = Environment.GetEnvironmentVariable("BF_LAUNCHER_SETTINGS");
        if (string.IsNullOrWhiteSpace(path)) path = AppPaths.SettingsFile;
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), Json);
                if (loaded is not null) return Normalize(loaded);
            }
        }
        catch
        {
            // повреждённый файл настроек заменяем значениями по умолчанию
        }
        return new LauncherSettings();
    }

    public static void Save(LauncherSettings settings)
    {
        var path = SettingsPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(Normalize(settings), Json);
        try
        {
            if (File.Exists(path))
            {
                var prev = File.ReadAllText(path);
                if (!string.Equals(prev, json, StringComparison.Ordinal))
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "settings.backup.json"), prev);
            }
        }
        catch
        {
        }
        File.WriteAllText(path, json);
    }

    public static string BackupBeforeImport()
    {
        try
        {
            var path = SettingsPath();
            if (!File.Exists(path)) return "";
            var target = Path.Combine(Path.GetDirectoryName(path)!, "settings.before-import.json");
            File.Copy(path, target, true);
            return target;
        }
        catch
        {
            return "";
        }
    }

    private static string SettingsPath()
    {
        var path = Environment.GetEnvironmentVariable("BF_LAUNCHER_SETTINGS");
        return string.IsNullOrWhiteSpace(path) ? AppPaths.SettingsFile : path;
    }

    private static LauncherSettings Normalize(LauncherSettings s)
    {
        s.RootPath = (s.RootPath ?? "").Trim().Trim('"');
        var expected = LauncherProduct.ExpectedProfileId; s.ProfileId = expected is "auto" ? (string.IsNullOrWhiteSpace(s.ProfileId) ? "auto" : s.ProfileId.Trim()) : expected;
        if (s.MySqlPort < 1 || s.MySqlPort > 65535) s.MySqlPort = 3306;
        if (string.IsNullOrWhiteSpace(s.PortalUrl)) s.PortalUrl = "http://localhost/";
        s.Language = Localization.Normalize(s.Language);
        s.HostIp = (s.HostIp ?? "").Trim();
        s.DnsDomain = (s.DnsDomain ?? "").Trim();
        s.DnsIp = (s.DnsIp ?? "").Trim();
        if (s.AutoStartIds is not null)
        {
            s.AutoStartIds = s.AutoStartIds
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        if (s.ClientDirs is not null)
        {
            var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in s.ClientDirs)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)) continue;
                normalized[pair.Key.Trim().ToLowerInvariant()] = pair.Value.Trim().Trim('"');
            }
            s.ClientDirs = normalized;
        }
        if (s.BotMods is not null)
        {
            var normalizedMods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in s.BotMods)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)) continue;
                normalizedMods[pair.Key.Trim().ToLowerInvariant()] = pair.Value.Trim();
            }
            s.BotMods = normalizedMods;
        }
        if (s.LaunchPresets is not null)
        {
            var normalizedPresets = new List<LaunchPreset>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in s.LaunchPresets)
            {
                if (preset is null) continue;
                var id = (preset.Id ?? "").Trim();
                if (id.Length == 0) id = LaunchPresetService.NewId();
                if (!seenIds.Add(id)) continue;
                var name = (preset.Name ?? "").Trim();
                if (name.Length == 0) name = id;
                var serviceIds = (preset.ServiceIds ?? new List<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                normalizedPresets.Add(new LaunchPreset
                {
                    Id = id,
                    Name = name,
                    ServiceIds = serviceIds,
                    OpenBattlelog = preset.OpenBattlelog,
                });
            }
            s.LaunchPresets = normalizedPresets;
            var selected = normalizedPresets.FirstOrDefault(p => string.Equals(p.Id, (s.SelectedPresetId ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            s.SelectedPresetId = (selected ?? normalizedPresets.FirstOrDefault())?.Id;
        }
        else
        {
            s.SelectedPresetId = null;
        }
        return s;
    }
}
