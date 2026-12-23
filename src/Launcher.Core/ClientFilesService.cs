using System.Security.Cryptography;

namespace Launcher.Core;

public sealed class ClientFileItem
{
    public string RelativePath { get; init; } = "";
    public string SourcePath { get; init; } = "";
    public string TargetPath { get; init; } = "";
    public bool TargetExists { get; init; }
    public bool UpToDate { get; init; }
    public long Size { get; init; }
}

public sealed class ClientFilesCheck
{
    public string GameKey { get; init; } = "";
    public string SourceDir { get; init; } = "";
    public string TargetDir { get; init; } = "";
    public bool SourceExists { get; init; }
    public List<ClientFileItem> Items { get; init; } = new();
    public int Missing => Items.Count(i => !i.TargetExists);
    public int Outdated => Items.Count(i => i.TargetExists && !i.UpToDate);
    public bool AllOk => SourceExists && Items.Count > 0 && Items.All(i => i.UpToDate);
}

public static class ClientFilesService
{
    public static readonly string[] Games = { "bf3", "bf4", "bfh", "mohw" };

    private static readonly Dictionary<string, string> LegacyClientFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bf3"] = "BF3",
        ["bf4"] = "BF4",
        ["bfh"] = "BFH",
        ["mohw"] = "MOHW",
        ["bc2"] = "BFBC2",
    };

    public static string SourceDir(string root, string gameKey)
    {
        var modern = Path.Combine(root, "client files", gameKey);
        if (Directory.Exists(modern)) return modern;
        if (LegacyClientFolders.TryGetValue(gameKey, out var legacyName))
        {
            var legacy = Path.Combine(root, "Client-Files", legacyName);
            if (Directory.Exists(legacy)) return legacy;
        }
        return modern;
    }

    public static ClientFilesCheck Check(string root, string gameKey, string targetDir)
    {
        var source = SourceDir(root, gameKey);
        var result = new ClientFilesCheck
        {
            GameKey = gameKey,
            SourceDir = source,
            TargetDir = targetDir ?? "",
            SourceExists = Directory.Exists(source),
        };
        if (!result.SourceExists || string.IsNullOrWhiteSpace(targetDir)) return result;

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories)
                     .Where(p => !p.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) &&
                                 !p.EndsWith(".launcher-bak", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(source, file);
            var target = Path.Combine(targetDir, rel);
            var targetExists = File.Exists(target);
            result.Items.Add(new ClientFileItem
            {
                RelativePath = rel,
                SourcePath = file,
                TargetPath = target,
                TargetExists = targetExists,
                UpToDate = targetExists && FilesEqual(file, target),
                Size = new FileInfo(file).Length,
            });
        }
        return result;
    }

    public static OperationResult Copy(string root, string gameKey, string targetDir, string language)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        try
        {
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir))
                return OperationResult.Failure(T("clients.err_no_target", targetDir ?? ""));
            var check = Check(root, gameKey, targetDir);
            if (!check.SourceExists) return OperationResult.Failure(T("clients.err_no_source", check.SourceDir));
            if (check.Items.Count == 0) return OperationResult.Failure(T("clients.err_empty_source", check.SourceDir));

            var copied = 0;
            foreach (var item in check.Items.Where(i => !i.UpToDate))
            {
                var dir = Path.GetDirectoryName(item.TargetPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (item.TargetExists)
                {
                    var backup = item.TargetPath + ".launcher-bak";
                    if (!File.Exists(backup)) File.Copy(item.TargetPath, backup, overwrite: false);
                }
                File.Copy(item.SourcePath, item.TargetPath, overwrite: true);
                copied++;
            }
            return copied == 0
                ? OperationResult.Success(T("clients.up_to_date", check.Items.Count, targetDir))
                : OperationResult.Success(T("clients.copied", copied, check.Items.Count, targetDir));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("clients.copy_failed", ex.Message));
        }
    }

    private static bool FilesEqual(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            using var sa = File.OpenRead(a);
            using var sb = File.OpenRead(b);
            var ha = SHA256.HashData(sa);
            var hb = SHA256.HashData(sb);
            return ha.AsSpan().SequenceEqual(hb);
        }
        catch
        {
            return false;
        }
    }
}
