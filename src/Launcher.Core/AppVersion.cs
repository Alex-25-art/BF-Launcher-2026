using System.Reflection;

namespace Launcher.Core;

public static class AppVersion
{
    public static string Informational { get; } = ResolveInformational();
    public static string Number { get; } = ParseNumber(Informational);
    public static string Suffix { get; } = ParseSuffix(Informational);
    public static bool IsBeta => string.Equals(Suffix, "beta", StringComparison.OrdinalIgnoreCase);

    private static string ResolveInformational()
    {
        var asm = typeof(AppVersion).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+');
            return (plus >= 0 ? info.Substring(0, plus) : info).Trim();
        }
        var version = asm.GetName().Version;
        return version is null ? "0.0.0" : version.Major + "." + version.Minor + "." + Math.Max(0, version.Build);
    }

    private static string ParseNumber(string info)
    {
        var dash = info.IndexOf('-');
        return dash > 0 ? info.Substring(0, dash) : info;
    }

    private static string ParseSuffix(string info)
    {
        var dash = info.IndexOf('-');
        return dash > 0 && dash < info.Length - 1 ? info.Substring(dash + 1) : "";
    }
}
