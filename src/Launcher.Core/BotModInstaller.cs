using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Launcher.Core;

public sealed class BotModInstallResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string ModId { get; init; } = "";
    public string GameKey { get; init; } = "";
    public string Folder { get; init; } = "";
    public string ModDisplay { get; init; } = "";
}

public static class BotModInstaller
{
    private sealed class DetectedPayload
    {
        public string Kind { get; set; } = "";
        public string LoaderFile { get; set; } = "";
        public string CoreName { get; set; } = "";
        public string LoadedPattern { get; set; } = "";
        public string LogPattern { get; set; } = "";
        public string AttachExeRel { get; set; } = "";
        public string AttachStartArgs { get; set; } = "--start";
        public string AttachStopArgs { get; set; } = "--stop";
        public string GameKey { get; set; } = "";
        public List<BotModInstallSpec> Install { get; set; } = new();
        public List<string> Check { get; set; } = new();
    }

    public static BotModInstallResult Install(string root, string sourcePath, string? gameOverride, string? nameOverride, string? versionOverride, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        BotModInstallResult Fail(string msg) => new() { Ok = false, Message = msg };
        string? tempDir = null;
        try
        {
            sourcePath = (sourcePath ?? "").Trim().Trim('"');
            if (sourcePath.Length == 0 || (!Directory.Exists(sourcePath) && !File.Exists(sourcePath)))
                return Fail(T("bots.install_err_path", sourcePath));
            var botsDir = Path.Combine(root, "Bots");
            Directory.CreateDirectory(botsDir);

            var isZip = File.Exists(sourcePath) && sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            string workRoot;
            if (isZip)
            {
                tempDir = Path.Combine(Path.GetTempPath(), "bf-mod-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                ZipFile.ExtractToDirectory(sourcePath, tempDir);
                workRoot = LocatePayloadRoot(tempDir);
            }
            else
            {
                if (!Directory.Exists(sourcePath)) return Fail(T("bots.install_err_path", sourcePath));
                workRoot = LocatePayloadRoot(Path.GetFullPath(sourcePath));
            }

            var rootFull = Path.GetFullPath(workRoot).TrimEnd(Path.DirectorySeparatorChar);
            var botsFull = Path.GetFullPath(botsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var inPlace = (rootFull + Path.DirectorySeparatorChar).StartsWith(botsFull, StringComparison.OrdinalIgnoreCase);

            BotModManifest? raw = null;
            var manifestPath = Path.Combine(rootFull, "mod.json");
            if (File.Exists(manifestPath))
            {
                try { raw = JsonSerializer.Deserialize<BotModManifest>(File.ReadAllText(manifestPath), BotModCatalog.JsonOptions); }
                catch { raw = null; }
            }

            var sourceLeaf = isZip ? Path.GetFileNameWithoutExtension(sourcePath) : Path.GetFileName(rootFull.TrimEnd(Path.DirectorySeparatorChar));
            var detected = DetectPayload(rootFull, sourceLeaf);
            var autoVersion = ExtractVersion(sourceLeaf);
            var autoName = AutoName(sourceLeaf, autoVersion);

            var game = FirstNonEmpty(gameOverride, raw?.Game, detected.GameKey).ToLowerInvariant();
            if (!BotModCatalog.KnownGames.Contains(game))
                return Fail(T("bots.install_err_game"));

            var kind = raw?.Attach is not null && !string.IsNullOrWhiteSpace(raw.Attach.Exe) && string.IsNullOrWhiteSpace(raw.Loader)
                ? "attach"
                : (detected.Kind.Length > 0 ? detected.Kind : (raw is not null ? "loader" : ""));
            if (kind.Length == 0)
                return Fail(T("bots.install_err_structure"));

            var manifest = new BotModManifest { Game = game };
            if (raw is not null)
            {
                manifest.Name = raw.Name;
                manifest.Version = raw.Version;
                manifest.Description = raw.Description;
                manifest.Loader = raw.Loader;
                manifest.Core = raw.Core;
                manifest.LoadedPattern = raw.LoadedPattern;
                manifest.LogPattern = raw.LogPattern;
                manifest.Attach = raw.Attach;
                manifest.Install = raw.Install;
                manifest.Check = raw.Check;
            }
            if (kind == "attach")
            {
                manifest.Attach ??= new BotModAttachSpec();
                if (string.IsNullOrWhiteSpace(manifest.Attach.Exe)) manifest.Attach.Exe = detected.AttachExeRel;
                manifest.Attach.StartArgs ??= detected.AttachStartArgs;
                manifest.Attach.StopArgs ??= detected.AttachStopArgs;
                manifest.Loader = null;
            }
            else
            {
                manifest.Loader = FirstNonEmpty(manifest.Loader, detected.LoaderFile, "xinput9_1_0.dll");
                manifest.Core = FirstNonEmpty(manifest.Core, detected.CoreName);
                manifest.LoadedPattern = FirstNonEmpty(manifest.LoadedPattern, detected.LoadedPattern);
                manifest.LogPattern = FirstNonEmpty(manifest.LogPattern, detected.LogPattern);
                if (manifest.Install is null || manifest.Install.Count == 0) manifest.Install = detected.Install;
                if (manifest.Check is null || manifest.Check.Count == 0) manifest.Check = detected.Check;
            }

            var name = FirstNonEmpty(nameOverride, manifest.Name, autoName);
            var version = FirstNonEmpty(versionOverride, manifest.Version, autoVersion);
            manifest.Name = name;
            manifest.Version = version;

            var existing = BotModCatalog.LoadAll(root)
                .Where(m => !string.Equals(Path.GetFullPath(m.Folder).TrimEnd(Path.DirectorySeparatorChar), rootFull, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var id = FirstNonEmpty(manifest.Id, MakeId(name, game));
            var uniqueId = id;
            var n = 2;
            while (existing.Any(m => string.Equals(m.Id, uniqueId, StringComparison.OrdinalIgnoreCase)))
                uniqueId = id + "-" + n++;
            manifest.Id = uniqueId;

            string target;
            if (inPlace)
            {
                target = rootFull;
            }
            else
            {
                var baseFolder = SanitizeFolderName(sourceLeaf);
                if (baseFolder.Length == 0) baseFolder = SanitizeFolderName(name);
                if (baseFolder.Length == 0) baseFolder = "mod-" + game;
                target = Path.Combine(botsDir, baseFolder);
                var k = 2;
                while (Directory.Exists(target)) target = Path.Combine(botsDir, baseFolder + " (" + k++ + ")");
                CopyDirectory(rootFull, target);
            }
            File.WriteAllText(Path.Combine(target, "mod.json"), JsonSerializer.Serialize(manifest, BotModCatalog.WriteOptions));

            var display = version.Length > 0 ? name + " " + version : name;
            return new BotModInstallResult
            {
                Ok = true,
                GameKey = game,
                ModId = manifest.Id,
                Folder = target,
                ModDisplay = display,
                Message = T("bots.install_ok", display, Path.GetFileName(target)),
            };
        }
        catch (Exception ex)
        {
            return Fail(T("bots.install_failed", ex.Message));
        }
        finally
        {
            if (tempDir is not null)
                try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static readonly string[] PayloadTopDirs = { "files", "out", "server", "bin", "BotMod", "Instance", "Data" };

    private static string LocatePayloadRoot(string dir)
    {
        if (File.Exists(Path.Combine(dir, "mod.json"))) return dir;
        foreach (var sub in Directory.GetDirectories(dir))
            if (File.Exists(Path.Combine(sub, "mod.json"))) return sub;
        var dirs = Directory.GetDirectories(dir);
        var files = Directory.GetFiles(dir);
        if (dirs.Length == 1 && files.Length == 0)
        {
            var leaf = Path.GetFileName(dirs[0]);
            if (!PayloadTopDirs.Any(p => string.Equals(p, leaf, StringComparison.OrdinalIgnoreCase)))
                return dirs[0];
        }
        return dir;
    }

    private static DetectedPayload DetectPayload(string folder, string sourceLeaf)
    {
        var d = new DetectedPayload();
        string[] files;
        try { files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories); }
        catch { return d; }

        string? FindFile(string name) => files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));

        var phoenix = FindFile("PhoenixAttach.exe");
        if (phoenix is not null)
        {
            d.Kind = "attach";
            d.GameKey = "bc2";
            d.AttachExeRel = Path.GetRelativePath(folder, phoenix);
            return d;
        }

        var corePath = FindFile("BotModCore.dll") ?? FindFile("ThugbotCore.dll");
        if (corePath is null) return d;
        var coreDir = Path.GetDirectoryName(corePath)!;
        d.Kind = "loader";
        d.CoreName = Path.GetFileName(corePath);
        var isThug = string.Equals(d.CoreName, "ThugbotCore.dll", StringComparison.OrdinalIgnoreCase);
        var relText = string.Join("\n", files.Select(f => Path.GetRelativePath(folder, f)));
        d.GameKey = isThug ? "bfh" : DetectGameFromText(relText + "\n" + sourceLeaf, relOnly: true);
        d.LoadedPattern = isThug ? "ThugbotCore.{port}.loaded.dll" : "BotModCore.loaded1_{port}.dll";
        d.LogPattern = isThug ? "Thugbot_{port}.log" : "BotMod_{port}.log";

        var coreFiles = files.Where(f => string.Equals(Path.GetDirectoryName(f), coreDir, StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileName).Where(n => n is not null).Cast<string>().ToList();
        var loader = coreFiles.FirstOrDefault(n =>
            n.StartsWith("xinput", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
            !n.Contains("_stock", StringComparison.OrdinalIgnoreCase) && !n.Contains("_orig", StringComparison.OrdinalIgnoreCase));
        loader ??= coreFiles.FirstOrDefault(n => string.Equals(n, "dinput8.dll", StringComparison.OrdinalIgnoreCase));
        d.LoaderFile = loader ?? "";

        var coreDirRel = Path.GetRelativePath(folder, coreDir);
        d.Install.Add(new BotModInstallSpec { From = coreDirRel, To = "server" });
        d.Check.Add("server\\" + d.CoreName);
        if (d.LoaderFile.Length > 0) d.Check.Add("server\\" + d.LoaderFile);

        var botModDir = Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).FirstOrDefault(dir =>
            string.Equals(Path.GetFileName(dir), "BotMod", StringComparison.OrdinalIgnoreCase));
        if (botModDir is not null && !string.Equals(botModDir, coreDir, StringComparison.OrdinalIgnoreCase))
            d.Install.Add(new BotModInstallSpec { From = Path.GetRelativePath(folder, botModDir), To = "BotMod", Config = true });
        return d;
    }

    private static string DetectGameFromText(string text, bool relOnly = false)
    {
        if (Regex.IsMatch(text, @"(?i)(bf4|battlefield[\s_-]?4|Battlefield_4_Server)")) return "bf4";
        if (Regex.IsMatch(text, @"(?i)(bf3|battlefield[\s_-]?3|Battlefield_3_Server)")) return "bf3";
        if (Regex.IsMatch(text, @"(?i)(bfh|hardline|Battlefield_BFH_Server)")) return "bfh";
        if (Regex.IsMatch(text, @"(?i)(bc2|bad.?company)")) return "bc2";
        return "";
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
            if (!string.IsNullOrWhiteSpace(v)) return v!.Trim();
        return "";
    }

    private static string AutoName(string leaf, string version)
    {
        var s = leaf ?? "";
        if (version.Length > 0)
        {
            s = Regex.Replace(s, @"\(\s*" + Regex.Escape(version) + @"\s*\)", " ");
            s = Regex.Replace(s, @"(?<![\d.])" + Regex.Escape(version) + @"(?![\d.])", " ");
        }
        s = Regex.Replace(s, @"[_\s-]+", " ").Trim(' ', '-', '_');
        return s.Length == 0 ? "mod" : s;
    }

    private static string ExtractVersion(string leaf)
    {
        var m = Regex.Match(leaf ?? "", @"(?<!\d)(\d{2}\.\d{2}\.\d{2}|\d+(?:\.\d+){1,3})(?!\d)");
        return m.Success ? m.Value : "";
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var s = new string((name ?? "").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return s.TrimEnd('.', ' ');
    }

    private static string MakeId(string name, string game)
    {
        var slug = Regex.Replace((name ?? "").ToLowerInvariant(), @"[^a-z0-9а-яё]+", "-").Trim('-');
        if (slug.Length == 0) slug = "mod";
        return slug + "-" + game;
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), true);
    }
}
