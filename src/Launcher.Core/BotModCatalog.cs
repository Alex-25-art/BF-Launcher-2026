using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace Launcher.Core;

public sealed class BotModManifest
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("game")] public string? Game { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("loader")] public string? Loader { get; set; }
    [JsonPropertyName("core")] public string? Core { get; set; }
    [JsonPropertyName("loadedPattern")] public string? LoadedPattern { get; set; }
    [JsonPropertyName("logPattern")] public string? LogPattern { get; set; }
    [JsonPropertyName("attach")] public BotModAttachSpec? Attach { get; set; }
    [JsonPropertyName("install")] public List<BotModInstallSpec>? Install { get; set; }
    [JsonPropertyName("check")] public List<string>? Check { get; set; }
}

public sealed class BotModAttachSpec
{
    [JsonPropertyName("exe")] public string? Exe { get; set; }
    [JsonPropertyName("startArgs")] public string? StartArgs { get; set; }
    [JsonPropertyName("stopArgs")] public string? StopArgs { get; set; }
}

public sealed class BotModInstallSpec
{
    [JsonPropertyName("from")] public string? From { get; set; }
    [JsonPropertyName("to")] public string? To { get; set; }
    [JsonPropertyName("config")] public bool Config { get; set; }
}

public sealed class BotModInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string GameKey { get; init; } = "";
    public string Description { get; init; } = "";
    public string Folder { get; init; } = "";
    public string Kind { get; init; } = "loader";
    public string LoaderFile { get; init; } = "";
    public string CoreName { get; init; } = "";
    public string LoadedPattern { get; init; } = "";
    public string LogPattern { get; init; } = "";
    public string AttachExe { get; init; } = "";
    public string AttachStartArgs { get; init; } = "--start";
    public string AttachStopArgs { get; init; } = "--stop";
    public List<BotModInstallEntry> Install { get; init; } = new();
    public List<string> Check { get; init; } = new();

    public string Display => string.IsNullOrWhiteSpace(Version) ? Name : Name + " " + Version;
    public override string ToString() => Display;
}

public sealed class BotModInstallEntry
{
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public bool Config { get; init; }
}

public sealed class BotModApplyResult
{
    public bool Ok { get; init; }
    public int Copied { get; init; }
    public int Cleaned { get; init; }
    public string SnapshotId { get; init; } = "";
    public string Message { get; init; } = "";
}

public static class BotModCatalog
{
    public static readonly string[] KnownGames = { "bc2", "bf3", "bf4", "bfh" };

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ServerDir(string root, string gameKey) => gameKey switch
    {
        "bf4" => Path.Combine(root, "Battlefield_4_Server"),
        "bf3" => Path.Combine(root, "Battlefield_3_Server"),
        "bfh" => Path.Combine(root, "Battlefield_BFH_Server"),
        "bc2" => Path.Combine(root, "Battlefield_bc2_Server"),
        _ => "",
    };

    public static string ModFilesDir(BotModInfo? mod) =>
        mod is not null && !string.IsNullOrWhiteSpace(mod.Folder) && Directory.Exists(mod.Folder) ? mod.Folder : "";

    public static string ConfigDir(string root, ServiceDefinition? def)
    {
        var game = def?.GameKey ?? "";
        var mod = def?.BotMod;
        if (string.Equals(game, "bc2", StringComparison.OrdinalIgnoreCase))
        {
            if (mod is not null && Directory.Exists(mod.Folder)) return mod.Folder;
            var legacy = Path.Combine(root, "Bots", "Project-Phoenix-BC2-3.1.1");
            return Directory.Exists(legacy) ? legacy : "";
        }
        if (string.Equals(game, "bfh", StringComparison.OrdinalIgnoreCase))
        {
            var srv = ServerDir(root, game);
            if (srv.Length > 0 && Directory.Exists(srv)) return srv;
        }
        if (game is "bf3" or "bf4")
        {
            var botMod = Path.Combine(root, "BotMod");
            if (Directory.Exists(botMod)) return botMod;
        }
        if (mod is not null && Directory.Exists(mod.Folder)) return mod.Folder;
        var serverDir = ServerDir(root, game);
        return serverDir.Length > 0 && Directory.Exists(serverDir) ? serverDir : "";
    }

    public static List<BotModInfo> LoadAll(string root)
    {
        var result = new List<BotModInfo>();
        if (string.IsNullOrWhiteSpace(root)) return result;
        var botsDir = Path.Combine(root, "Bots");
        if (!Directory.Exists(botsDir)) return result;
        string[] dirs;
        try { dirs = Directory.GetDirectories(botsDir); }
        catch { return result; }
        foreach (var dir in dirs.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var manifestPath = Path.Combine(dir, "mod.json");
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<BotModManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (m is null) continue;
                var game = (m.Game ?? "").Trim().ToLowerInvariant();
                if (!KnownGames.Contains(game)) continue;
                var id = string.IsNullOrWhiteSpace(m.Id) ? Path.GetFileName(dir) : m.Id!.Trim();
                var attachExe = "";
                if (!string.IsNullOrWhiteSpace(m.Attach?.Exe))
                    attachExe = Path.GetFullPath(Path.Combine(dir, m.Attach!.Exe!.Trim().Replace('/', Path.DirectorySeparatorChar)));
                var kind = attachExe.Length > 0 && string.IsNullOrWhiteSpace(m.Loader) ? "attach" : "loader";
                var loader = kind == "loader" ? (string.IsNullOrWhiteSpace(m.Loader) ? "xinput9_1_0.dll" : m.Loader!.Trim()) : "";
                var install = new List<BotModInstallEntry>();
                if (m.Install is not null)
                    foreach (var e in m.Install)
                        if (!string.IsNullOrWhiteSpace(e.From) && !string.IsNullOrWhiteSpace(e.To))
                            install.Add(new BotModInstallEntry { From = e.From!.Trim(), To = e.To!.Trim(), Config = e.Config });
                result.Add(new BotModInfo
                {
                    Id = id,
                    Name = string.IsNullOrWhiteSpace(m.Name) ? Path.GetFileName(dir) : m.Name!.Trim(),
                    Version = (m.Version ?? "").Trim(),
                    GameKey = game,
                    Description = (m.Description ?? "").Trim(),
                    Folder = dir,
                    Kind = kind,
                    LoaderFile = loader,
                    CoreName = (m.Core ?? "").Trim(),
                    LoadedPattern = (m.LoadedPattern ?? "").Trim(),
                    LogPattern = (m.LogPattern ?? "").Trim(),
                    AttachExe = attachExe,
                    AttachStartArgs = string.IsNullOrWhiteSpace(m.Attach?.StartArgs) ? "--start" : m.Attach!.StartArgs!.Trim(),
                    AttachStopArgs = string.IsNullOrWhiteSpace(m.Attach?.StopArgs) ? "--stop" : m.Attach!.StopArgs!.Trim(),
                    Install = install,
                    Check = m.Check?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList() ?? new List<string>(),
                });
            }
            catch
            {
            }
        }
        return result;
    }

    public static List<BotModInfo> ModsFor(string root, string gameKey) =>
        LoadAll(root).Where(m => string.Equals(m.GameKey, gameKey, StringComparison.OrdinalIgnoreCase)).ToList();

    public static BotModInfo? Resolve(string root, LauncherSettings settings, string gameKey)
    {
        var mods = ModsFor(root, gameKey);
        if (mods.Count == 0) return null;
        if (settings.BotMods is not null && settings.BotMods.TryGetValue(gameKey, out var id) && !string.IsNullOrWhiteSpace(id))
        {
            var chosen = mods.FirstOrDefault(m => string.Equals(m.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (chosen is not null) return chosen;
        }
        return mods.FirstOrDefault(m => IsInstalled(root, m)) ?? mods[0];
    }

    public static List<BotModInfo> UpdateCandidates(string root, string gameKey, BotModInfo current)
    {
        var name = current.Name.Trim();
        return ModsFor(root, gameKey)
            .Where(m => !string.Equals(m.Id, current.Id, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(m.Name.Trim(), name, StringComparison.OrdinalIgnoreCase) &&
                        IsNewerVersion(m.Version, current.Version))
            .OrderBy(m => m.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool IsNewerVersion(string? candidate, string? current)
    {
        var a = ParseVersionParts(candidate);
        var b = ParseVersionParts(current);
        if (a is not null && b is not null)
        {
            var len = Math.Max(a.Length, b.Length);
            for (var i = 0; i < len; i++)
            {
                var x = i < a.Length ? a[i] : 0;
                var y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }
        return a is not null && b is null;
    }

    private static int[]? ParseVersionParts(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return null;
        var m = Regex.Match(text, @"\d+(?:\.\d+)*");
        if (!m.Success) return null;
        return m.Value.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
    }

    public static bool IsInstalled(string root, ServiceDefinition def) => def.BotMod is not null && IsInstalled(root, def.BotMod);

    public static bool IsInstalled(string root, BotModInfo mod)
    {
        if (mod.Kind == "attach")
            return !string.IsNullOrEmpty(mod.AttachExe) && File.Exists(mod.AttachExe);
        var serverDir = ServerDir(root, mod.GameKey);
        if (serverDir.Length == 0 || !Directory.Exists(serverDir)) return false;
        if (mod.Check.Count > 0)
        {
            foreach (var rel in mod.Check)
            {
                var dest = ResolveCheckPath(root, serverDir, rel);
                if (dest.Length == 0 || !File.Exists(dest)) return false;
                var payload = FindPayloadFile(mod, rel);
                if (payload is not null && new FileInfo(payload).Length != new FileInfo(dest).Length) return false;
            }
            return true;
        }
        if (!string.IsNullOrEmpty(mod.LoaderFile))
        {
            var loaderDest = Path.Combine(serverDir, mod.LoaderFile);
            if (!File.Exists(loaderDest)) return false;
            var payloadLoader = FindPayloadFile(mod, "server/" + mod.LoaderFile);
            if (payloadLoader is not null && new FileInfo(payloadLoader).Length != new FileInfo(loaderDest).Length) return false;
            return true;
        }
        return false;
    }

    public static string CheckLoaded(string root, ServiceDefinition def, int? pid = null)
    {
        var mod = def.BotMod;
        if (mod is null || mod.Kind != "loader") return "";
        if (def.Ports.Length == 0) return "";
        if (string.IsNullOrEmpty(mod.LogPattern) && string.IsNullOrEmpty(mod.LoadedPattern)) return "";
        var serverDir = ServerDir(root, def.GameKey);
        if (serverDir.Length == 0 || !Directory.Exists(serverDir)) return "none";
        DateTime? start = null;
        if (pid is int p && p > 0)
        {
            try { start = Process.GetProcessById(p).StartTime; } catch { }
        }
        var port = def.Ports[0].ToString();
        var patterns = new List<string>();
        if (!string.IsNullOrEmpty(mod.LogPattern)) patterns.Add(mod.LogPattern);
        if (!string.IsNullOrEmpty(mod.LoadedPattern)) patterns.Add(mod.LoadedPattern);
        var anyExists = false;
        var wrong = false;
        foreach (var pat in patterns)
        {
            var file = Path.Combine(serverDir, pat.Replace("{port}", port));
            if (!File.Exists(file)) continue;
            anyExists = true;
            var stamp = new FileInfo(file).LastWriteTime;
            if (start is not null)
            {
                if (stamp < start.Value.AddSeconds(-5)) continue;
            }
            else if (stamp < DateTime.Now.AddMinutes(-30))
            {
                continue;
            }
            if (!string.Equals(pat, mod.LogPattern, StringComparison.Ordinal) && !string.IsNullOrEmpty(mod.CoreName))
            {
                var core = FindPayloadFile(mod, "server/" + mod.CoreName);
                if (core is not null && new FileInfo(core).Length != new FileInfo(file).Length)
                {
                    wrong = true;
                    continue;
                }
            }
            return "loaded";
        }
        if (wrong) return "wrong";
        return anyExists ? "stale" : "none";
    }

    public static BotModApplyResult Apply(string root, string gameKey, BotModInfo mod, string language, string? serverLabel = null, BotModInfo? previous = null)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        BotModApplyResult Fail(string message) => new() { Ok = false, Message = message };

        if (!string.Equals(mod.GameKey, gameKey, StringComparison.OrdinalIgnoreCase))
            return Fail(T("bots.mod_game_mismatch", mod.Display));
        if (!Directory.Exists(mod.Folder))
            return Fail(T("bots.mod_files_missing", mod.Display, mod.Folder));
        if (mod.Kind == "attach")
        {
            if (string.IsNullOrEmpty(mod.AttachExe) || !File.Exists(mod.AttachExe))
                return Fail(T("bots.mod_files_missing", mod.Display, mod.AttachExe));
            return new BotModApplyResult { Ok = true, Message = T("bots.mod_already", mod.Display) };
        }
        var serverDir = ServerDir(root, gameKey);
        if (serverDir.Length == 0 || !Directory.Exists(serverDir))
            return Fail(T("bots.mod_server_missing", serverDir));
        if (IsInstalled(root, mod))
            return new BotModApplyResult { Ok = true, Message = T("bots.mod_already", mod.Display) };

        var cleanupPlan = new List<string>();
        if (previous is not null && previous.Kind == "loader" &&
            !string.Equals(previous.Id, mod.Id, StringComparison.OrdinalIgnoreCase))
            cleanupPlan = PlanCleanup(root, serverDir, previous, mod);

        var affected = new List<string>(cleanupPlan);
        try
        {
            foreach (var (src, dst, config) in EnumeratePayload(mod, serverDir, root))
            {
                if (!File.Exists(dst)) continue;
                if (new FileInfo(src).Length == new FileInfo(dst).Length) continue;
                if (config) continue;
                affected.Add(dst);
            }
        }
        catch (Exception ex)
        {
            return Fail(T("bots.mod_apply_failed", mod.Display, ex.Message));
        }

        var snapshotId = affected.Count > 0
            ? SettingsBackupService.CreateSnapshot(root, gameKey + "-bots", serverLabel ?? (gameKey + "-bots"), gameKey, affected, "before-mod") ?? ""
            : "";

        var cleaned = 0;
        foreach (var stale in cleanupPlan)
        {
            try
            {
                var bak = stale + ".launcher-bak";
                if (File.Exists(bak)) File.Copy(bak, stale, overwrite: true);
                else File.Delete(stale);
                cleaned++;
            }
            catch
            {
            }
        }

        var copied = 0;
        try
        {
            foreach (var (src, dst, config) in EnumeratePayload(mod, serverDir, root))
            {
                var dstFolder = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dstFolder)) Directory.CreateDirectory(dstFolder);
                if (File.Exists(dst))
                {
                    if (new FileInfo(src).Length == new FileInfo(dst).Length) continue;
                    if (config) continue;
                    var bak = dst + ".launcher-bak";
                    if (!File.Exists(bak)) File.Copy(dst, bak, false);
                }
                File.Copy(src, dst, true);
                copied++;
            }
        }
        catch (Exception ex)
        {
            return Fail(T("bots.mod_apply_failed", mod.Display, ex.Message));
        }

        var message = copied == 0
            ? (cleaned > 0 ? T("bots.mod_cleaned", mod.Display, cleaned) : T("bots.mod_already", mod.Display))
            : T("bots.mod_applied", mod.Display, copied);
        if (copied > 0 && cleaned > 0) message += " · " + T("bots.mod_cleaned", mod.Display, cleaned);
        return new BotModApplyResult { Ok = true, Copied = copied, Cleaned = cleaned, SnapshotId = snapshotId, Message = message };
    }

    private static List<string> PlanCleanup(string root, string serverDir, BotModInfo previous, BotModInfo current)
    {
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stale = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var (_, dst, _) in EnumeratePayload(current, serverDir, root))
                keep.Add(dst);
            foreach (var (src, dst, config) in EnumeratePayload(previous, serverDir, root))
            {
                if (config) continue;
                if (!dst.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                if (keep.Contains(dst)) continue;
                if (!File.Exists(dst)) continue;
                if (new FileInfo(src).Length != new FileInfo(dst).Length) continue;
                if (seen.Add(dst)) stale.Add(dst);
            }
        }
        catch
        {
        }
        return stale;
    }

    private static IEnumerable<(string Src, string Dest, bool Config)> EnumeratePayload(BotModInfo mod, string serverDir, string root)
    {
        foreach (var entry in mod.Install)
        {
            var fromDir = Path.Combine(mod.Folder, entry.From.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(fromDir)) continue;
            var to = entry.To.Trim();
            var toDir = string.Equals(to, "server", StringComparison.OrdinalIgnoreCase)
                ? serverDir
                : Path.Combine(root, to.Replace('/', Path.DirectorySeparatorChar));
            foreach (var src in Directory.GetFiles(fromDir, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var rel = Path.GetRelativePath(fromDir, src);
                var destRel = MapDestRel(mod, src, rel);
                yield return (src, Path.Combine(toDir, destRel), entry.Config);
            }
        }
    }

    private static string MapDestRel(BotModInfo mod, string src, string rel)
    {
        if (!string.IsNullOrEmpty(mod.LoaderFile))
        {
            var name = Path.GetFileName(src);
            var loaderBase = Path.GetFileNameWithoutExtension(mod.LoaderFile);
            if (name.StartsWith(loaderBase + "_stock", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(Path.GetDirectoryName(rel) ?? "", loaderBase + "_orig.dll");
        }
        return rel;
    }

    private static string ResolveCheckPath(string root, string serverDir, string rel)
    {
        var r = rel.Replace('\\', '/').TrimStart('/');
        if (r.StartsWith("server/", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(serverDir, r.Substring("server/".Length).Replace('/', Path.DirectorySeparatorChar));
        return Path.Combine(root, r.Replace('/', Path.DirectorySeparatorChar));
    }

    public static string? FindPayloadFile(BotModInfo mod, string checkRel)
    {
        var rel = checkRel.Replace('\\', '/').TrimStart('/');
        foreach (var entry in mod.Install)
        {
            var to = entry.To.Replace('\\', '/').Trim('/');
            var from = entry.From.Replace('\\', '/').Trim('/');
            if (to.Length == 0) continue;
            if (!rel.StartsWith(to + "/", StringComparison.OrdinalIgnoreCase)) continue;
            var rest = rel.Substring(to.Length + 1);
            var candidate = Path.Combine(mod.Folder, from.Replace('/', Path.DirectorySeparatorChar), rest.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
