using System.Text;
using System.Text.RegularExpressions;

namespace Launcher.Core;

public sealed class LogMasker
{
    private const string MaskToken = "***";
    private static readonly Regex AdminPasswordRx = new(@"([+-]?admin\.password\s+)(""[^""]*""|'[^']*'|[^\s""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PasswordRx = new(@"([+-]password\s+)(""[^""]*""|'[^']*'|[^\s""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AdminPasswordEnvRx = new(@"(\bADMINPASSWORD\s*=\s*)(""[^""]*""|'[^']*'|[^\s""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CliPasswordRx = new(@"(--password=)(\S+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ArgLineRx = new(@"^(?<pre>.*?\[(?<id>[A-Za-z0-9_-]+)!?\]\s+)(?<num>\d+):\s?(?<val>.*)$", RegexOptions.Compiled);
    private static readonly HashSet<string> SecretArgNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "+admin.password", "-admin.password", "admin.password", "-password", "+password",
    };

    private readonly object _gate = new();
    private readonly Dictionary<string, int> _pendingValueIndex = new(StringComparer.OrdinalIgnoreCase);

    public string Mask(string message)
    {
        if (string.IsNullOrEmpty(message)) return message;
        var masked = MaskInline(message);
        var m = ArgLineRx.Match(masked);
        if (!m.Success || !int.TryParse(m.Groups["num"].Value, out var index)) return masked;
        var id = m.Groups["id"].Value;
        lock (_gate)
        {
            if (_pendingValueIndex.TryGetValue(id, out var expected))
            {
                _pendingValueIndex.Remove(id);
                if (expected == index)
                    return masked.Substring(0, m.Groups["val"].Index) + MaskToken;
            }
            var value = m.Groups["val"].Value.Trim().Trim('"');
            if (SecretArgNames.Contains(value)) _pendingValueIndex[id] = index + 1;
        }
        return masked;
    }

    public static string MaskInline(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = AdminPasswordRx.Replace(text, m => m.Groups[1].Value + "\"" + MaskToken + "\"");
        result = PasswordRx.Replace(result, m => m.Groups[1].Value + "\"" + MaskToken + "\"");
        result = AdminPasswordEnvRx.Replace(result, m => m.Groups[1].Value + MaskToken);
        result = CliPasswordRx.Replace(result, m => m.Groups[1].Value + MaskToken);
        return result;
    }

    public static string MaskMultiline(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var masker = new LogMasker();
        for (var i = 0; i < lines.Length; i++) lines[i] = masker.Mask(lines[i]);
        return string.Join(Environment.NewLine, lines);
    }

    public static bool SanitizeFile(string path)
    {
        var tempPath = path + ".sanitize.tmp";
        try
        {
            if (!File.Exists(path)) return false;
            var lines = File.ReadAllLines(path);
            var masker = new LogMasker();
            var changed = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var masked = masker.Mask(lines[i]);
                if (string.Equals(masked, lines[i], StringComparison.Ordinal)) continue;
                lines[i] = masked;
                changed = true;
            }
            if (!changed) return false;
            File.WriteAllLines(tempPath, lines, new UTF8Encoding(false));
            File.Move(tempPath, path, true);
            return true;
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            return false;
        }
    }
}
