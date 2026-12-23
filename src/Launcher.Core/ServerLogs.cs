using System.Text;

namespace Launcher.Core;

public sealed class LogBaseline
{
    public string? Path { get; init; }
    public long Length { get; init; }
}

public static class ServerLogs
{
    public static string GameDirName(string gameKey) => gameKey switch
    {
        "bf4" => "Battlefield_4_Server",
        "bf3" => "Battlefield_3_Server",
        "bfh" => "Battlefield_BFH_Server",
        "bc2" => "Battlefield_bc2_Server",
        _ => "",
    };

    public static bool IsBlazeGame(ServiceDefinition def) => def.GameKey is "bf4" or "bf3" or "bfh";

    public static bool IsMaseGame(ServiceDefinition def) => def.GameKey == "bc2";

    public static bool ContainsMaseReady(string text) =>
        text.Contains("OnConnectionReady(", StringComparison.Ordinal) ||
        text.Contains("accepting players from the Plasma backend", StringComparison.Ordinal);

    public static bool ContainsMaseLost(string text) =>
        text.Contains("OnConnectionLost(", StringComparison.Ordinal);

    public static string? FindLatestLog(ServiceDefinition def, string root)
    {
        try
        {
            var dirName = GameDirName(def.GameKey);
            if (dirName.Length == 0 || string.IsNullOrEmpty(def.InstanceFolder)) return null;
            var instanceDir = Path.Combine(root, dirName, def.InstanceFolder);
            var logsDir = Path.Combine(instanceDir, "Logs");
            var searchDir = Directory.Exists(logsDir) ? logsDir : instanceDir;
            if (!Directory.Exists(searchDir)) return null;
            return Directory.GetFiles(searchDir, "RuntimeLog*.log")
                .OrderByDescending(p => System.IO.File.GetLastWriteTimeUtc(p))
                .ThenByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public static LogBaseline CaptureBaseline(ServiceDefinition def, string root)
    {
        var path = FindLatestLog(def, root);
        if (path is null) return new LogBaseline();
        try { return new LogBaseline { Path = path, Length = new FileInfo(path).Length }; }
        catch { return new LogBaseline(); }
    }

    public static string ReadSegment(string path, long fromOffset, int maxBytes)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = fs.Length;
            var start = fromOffset > 0 && fromOffset <= length ? fromOffset : 0;
            if (length - start > maxBytes) start = length - maxBytes;
            if (start < 0) start = 0;
            fs.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[length - start];
            var read = 0;
            while (read < buffer.Length)
            {
                var n = fs.Read(buffer, read, buffer.Length - read);
                if (n <= 0) break;
                read += n;
            }
            return Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch
        {
            return "";
        }
    }

    public static string ReadTail(string path, int maxBytes = 256 * 1024) => ReadSegment(path, 0, maxBytes);

    public static bool ContainsBlazeMarker(string text) =>
        text.Contains("Blaze Game created successfully.", StringComparison.Ordinal) ||
        text.Contains("ExpressLogin Succeeded", StringComparison.Ordinal);

    public static bool ContainsDuplicateLogin(string text) =>
        text.Contains("ERR_DUPLICATE_LOGIN", StringComparison.Ordinal) ||
        text.Contains("ExpressLogin Failed", StringComparison.Ordinal);

    /// <summary>Читает только данные, появившиеся в логе после запуска сервера.</summary>
    public static string ReadNewLogText(ServiceDefinition def, string root, LogBaseline baseline)
    {
        var latest = FindLatestLog(def, root);
        if (latest is null) return "";
        long offset = 0;
        if (baseline.Path is not null && string.Equals(latest, baseline.Path, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var len = new FileInfo(latest).Length;
                if (len >= baseline.Length) offset = baseline.Length;
            }
            catch
            {
                offset = 0;
            }
        }
        return ReadSegment(latest, offset, 512 * 1024);
    }

    /// <summary>Ищет признаки успешного входа в Blaze только в данных, появившихся после запуска сервера.</summary>
    public static bool HasBlazeMarkerSince(ServiceDefinition def, string root, LogBaseline baseline) =>
        ContainsBlazeMarker(ReadNewLogText(def, root, baseline));

    public static bool HasDuplicateLoginSince(ServiceDefinition def, string root, LogBaseline baseline) =>
        ContainsDuplicateLogin(ReadNewLogText(def, root, baseline));

    public static string ReadTailLines(string path, int maxLines = 200)
    {
        var text = ReadTail(path, 512 * 1024).Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        if (lines.Length > 0 && lines[lines.Length - 1].Length == 0) lines = lines[..^1];
        if (lines.Length <= maxLines) return string.Join(Environment.NewLine, lines);
        return string.Join(Environment.NewLine, lines[^maxLines..]);
    }

    public static string TailServerLog(ServiceDefinition def, string root, int maxLines = 200)
    {
        var log = FindLatestLog(def, root);
        return log is null ? "" : ReadTailLines(log, maxLines);
    }
}
