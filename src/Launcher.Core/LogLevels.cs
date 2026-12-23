using System.Text.RegularExpressions;

namespace Launcher.Core;

public enum LogLevelKind
{
    Info,
    Warn,
    Error,
}

public static class LogLevels
{
    private static readonly string[] ErrorMarkers =
    {
        "ошибк", "не удалось", "сбой", "критич", "error", "failed", "failure", "exception", "fatal",
        "erreur", "échec", "echec", "fehler", "fehlgeschlagen", "chyba", "selhalo", "selhání", "错误", "失败",
        "fallo", "falló", "no se pudo",
    };

    private static readonly string[] WarnMarkers =
    {
        "предупрежд", "внимание", "не найден", "не найдено", "пропущ", "устарел", "warning", "warn",
        "attention", "achtung", "hinweis", "varování", "警告", "aviso", "advertencia", "precaución",
    };

    private static readonly Regex ServerLevelColon = new(@":\s*(info|warning|warn|error|critical|fatal)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ServerLevelToken = new(@"(?:^|[\[\(])\s*(info|warning|warn|error|critical|fatal)\s*(?=$|[\]\):])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ServerLevelShort = new(@"(?:^|[\s\]\)])\s*(info|warning|warn|error|critical|fatal)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static LogLevelKind ClassifyLauncherLine(string? line)
    {
        var text = (line ?? "").ToLowerInvariant();
        foreach (var marker in ErrorMarkers)
            if (text.Contains(marker, StringComparison.Ordinal)) return LogLevelKind.Error;
        foreach (var marker in WarnMarkers)
            if (text.Contains(marker, StringComparison.Ordinal)) return LogLevelKind.Warn;
        return LogLevelKind.Info;
    }

    public static LogLevelKind ClassifyServerLine(string? line, LogLevelKind previous)
    {
        var text = line ?? "";
        var match = ServerLevelColon.Match(text);
        if (!match.Success) match = ServerLevelToken.Match(text);
        if (!match.Success) match = ServerLevelShort.Match(text);
        if (!match.Success) return previous;
        return match.Groups[1].Value.ToLowerInvariant() switch
        {
            "info" => LogLevelKind.Info,
            "warning" or "warn" => LogLevelKind.Warn,
            _ => LogLevelKind.Error,
        };
    }

    public static bool Matches(LogLevelKind level, string? filter) => (filter ?? "all").ToLowerInvariant() switch
    {
        "info" => level == LogLevelKind.Info,
        "warn" => level == LogLevelKind.Warn,
        "error" => level == LogLevelKind.Error,
        _ => true,
    };
}
