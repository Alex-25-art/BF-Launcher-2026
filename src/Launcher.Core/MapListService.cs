using System.Text;

namespace Launcher.Core;

public sealed class MapListLoadResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string Path { get; init; } = "";
    public string Text { get; init; } = "";
}

public sealed class MapListEntry
{
    public string Map { get; set; } = "";
    public string Mode { get; set; } = "";
    public int Rounds { get; set; } = 1;
}

public static class MapListService
{
    public static string? MapListPath(string root, ServiceDefinition def)
    {
        var dirName = ServerLogs.GameDirName(def.GameKey);
        if (dirName.Length == 0 || string.IsNullOrEmpty(def.InstanceFolder)) return null;
        var instanceDir = Path.Combine(root, dirName, def.InstanceFolder);
        if (!Directory.Exists(instanceDir)) return null;
        if (def.GameKey == "bc2") return Path.Combine(instanceDir, "maplist.txt");
        var admin = Path.Combine(instanceDir, "Admin");
        if (Directory.Exists(admin))
        {
            var direct = Path.Combine(admin, "MapList.txt");
            if (File.Exists(direct)) return direct;
            try
            {
                var found = Directory.GetFiles(admin, "MapList.txt", SearchOption.TopDirectoryOnly).FirstOrDefault();
                if (found is not null) return found;
            }
            catch
            {
            }
            return direct;
        }
        return Path.Combine(instanceDir, "maplist.txt");
    }

    public static MapListLoadResult Load(string root, ServiceDefinition def, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var path = MapListPath(root, def);
        if (path is null) return new MapListLoadResult { Ok = false, Message = T("maplist.err_unavailable") };
        if (!File.Exists(path)) return new MapListLoadResult { Ok = false, Path = path, Message = T("maplist.err_missing", path) };
        try
        {
            return new MapListLoadResult { Ok = true, Path = path, Text = File.ReadAllText(path) };
        }
        catch (Exception ex)
        {
            return new MapListLoadResult { Ok = false, Path = path, Message = T("maplist.err_read", ex.Message) };
        }
    }

    private static string NormalizeText(string? text) =>
        (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');

    public static List<MapListEntry> ParseEntries(string gameKey, string? text)
    {
        var entries = new List<MapListEntry>();
        if (string.IsNullOrWhiteSpace(text)) return entries;
        if (gameKey == "bc2")
        {
            var mode = "CONQUEST";
            var first = true;
            foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (first && parts.Length == 1 && !parts[0].Contains('/'))
                {
                    mode = parts[0].ToUpperInvariant();
                    first = false;
                    continue;
                }
                first = false;
                var code = parts[0];
                if (code.StartsWith("Levels/", StringComparison.OrdinalIgnoreCase)) code = code.Substring("Levels/".Length);
                if (code.Length == 0) continue;
                var rounds = parts.Length >= 2 && int.TryParse(parts[1], out var r) && r > 0 ? r : 1;
                entries.Add(new MapListEntry { Map = code, Mode = mode, Rounds = Math.Clamp(rounds, 1, 99) });
            }
            return entries;
        }
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var rounds = parts.Length >= 3 && int.TryParse(parts[2], out var r) && r > 0 ? r : 1;
            entries.Add(new MapListEntry { Map = parts[0], Mode = parts[1], Rounds = Math.Clamp(rounds, 1, 99) });
        }
        return entries;
    }

    public static string FormatEntries(string gameKey, IEnumerable<MapListEntry> entries)
    {
        var list = entries.Where(e => !string.IsNullOrWhiteSpace(e.Map) && !string.IsNullOrWhiteSpace(e.Mode)).ToList();
        if (gameKey == "bc2")
        {
            var lines = new List<string> { list.Count > 0 ? list[0].Mode.ToUpperInvariant() : "CONQUEST" };
            lines.AddRange(list.Select(e => "Levels/" + e.Map + " " + Math.Clamp(e.Rounds, 1, 99)));
            return string.Join("\n", lines);
        }
        return string.Join("\n", list.Select(e => e.Map + " " + e.Mode + " " + Math.Clamp(e.Rounds, 1, 99)));
    }

    public static OperationResult Save(string root, ServiceDefinition def, string text, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        var path = MapListPath(root, def);
        if (path is null) return OperationResult.Failure(T("maplist.err_unavailable"));
        try
        {
            var normalized = NormalizeText(text);
            var content = normalized.Length == 0 ? "" : normalized.Replace("\n", "\r\n") + "\r\n";
            if (File.Exists(path))
            {
                var old = File.ReadAllText(path);
                if (string.Equals(NormalizeText(old), normalized, StringComparison.Ordinal)) return OperationResult.Success(T("maplist.no_changes"));
                var backup = path + ".launcher-bak";
                if (!File.Exists(backup)) File.Copy(path, backup, overwrite: false);
            }
            else
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return OperationResult.Success(T("maplist.saved", path));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("maplist.err_write", ex.Message));
        }
    }
}
