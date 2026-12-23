namespace Launcher.Core;

public static class LauncherProduct
{
    public static string Suffix { get; } = ResolveSuffix();

    public static string DisplayName => Suffix switch
    {
        "2026" => "BF-Portable 2026 Launcher",
        "2025" => "BF-Portable 2025 Launcher",
        _ => "BF-Portable Launcher",
    };

    public static string DataDirectorySuffix => Suffix is "2026" or "2025" ? "-" + Suffix : "";

    /// <summary>Р•СЃР»Рё exe вЂ” СЃРїРµС†РёР°Р»РёР·РёСЂРѕРІР°РЅРЅС‹Р№ (2026/2025), С‚Рѕ СЌС‚Рѕ РµРіРѕ РїСЂРѕС„РёР»СЊ; РёРЅР°С‡Рµ В«autoВ».</summary>
    public static string ExpectedProfileId => Suffix is "2026" or "2025" ? Suffix : "auto";

    public static string WindowTitle => DisplayName + " вЂ” " + AppVersion.Informational;

    public static string AboutText => DisplayName + " " + AppVersion.Informational;

    public static string ToolbarTitle => DisplayName;

    public static string VersionLabel() =>
        AppVersion.IsBeta ? "Р‘РµС‚Р° " + AppVersion.Number : "v" + AppVersion.Informational;

    public static bool IsBotsPageRelevant => Suffix is "2026" or "2025";

    private static string ResolveSuffix()
    {
        try
        {
            var path = Environment.ProcessPath ?? "";
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name.Contains("-2026-", System.StringComparison.OrdinalIgnoreCase)) return "2026";
            if (name.Contains("-2025-", System.StringComparison.OrdinalIgnoreCase)) return "2025";
            // CLI (bf-launcher-cli) общий — суффикс берём из имени родительской папки сборки.
            var parent = System.IO.Path.GetDirectoryName(path) ?? "";
            var grandparent = System.IO.Path.GetDirectoryName(parent) ?? "";
            var grandparentName = System.IO.Path.GetFileName(grandparent);
            if (grandparentName.Contains("BF-Portable2026", System.StringComparison.OrdinalIgnoreCase)) return "2026";
            if (grandparentName.Contains("BF-Portable2025", System.StringComparison.OrdinalIgnoreCase)) return "2025";
            var parentName = System.IO.Path.GetFileName(parent);
            if (parentName.Contains("BF-Portable2026", System.StringComparison.OrdinalIgnoreCase)) return "2026";
            if (parentName.Contains("BF-Portable2025", System.StringComparison.OrdinalIgnoreCase)) return "2025";
        }
        catch
        {
        }
        return "auto";
    }
}
