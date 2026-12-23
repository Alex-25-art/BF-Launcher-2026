using System.Text;
using System.Text.RegularExpressions;

namespace Launcher.Core;

public sealed class ConfigGenerator
{
    private readonly string _root;
    private readonly LauncherSettings _settings;

    public ConfigGenerator(string root, LauncherSettings settings)
    {
        _root = root;
        _settings = settings;
    }

    public IReadOnlyList<ConfigChange> Check() => Run(apply: false);
    public IReadOnlyList<ConfigChange> Apply() => Run(apply: true);

    private List<ConfigChange> Run(bool apply)
    {
        var xampp = Path.Combine(_root, "Xampp");
        var apacheDir = Path.Combine(xampp, "apache");
        var htdocs = Path.Combine(xampp, "htdocs");
        var mysqlDir = Path.Combine(xampp, "mysql");
        var phpDir = Path.Combine(xampp, "php");
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(_settings.Language, key) : Localization.F(_settings.Language, key, args);

        var changes = new List<ConfigChange>();

        changes.Add(Process(Path.Combine(apacheDir, "conf", "httpd.conf"), apply, text =>
        {
            text = Regex.Replace(text, "(?m)^(\\s*ServerRoot\\s+)\"[^\"]*\"", m => m.Groups[1].Value + "\"" + apacheDir + "\"");
            text = Regex.Replace(text, "(?m)^(\\s*DocumentRoot\\s+)\"[^\"]*\"", m => m.Groups[1].Value + "\"" + htdocs + "\"");
            text = Regex.Replace(text, "(?m)^(\\s*<Directory\\s+)\"[^\"]*htdocs[^\"]*\"(\\s*>)", m => m.Groups[1].Value + "\"" + htdocs + "\"" + m.Groups[2].Value);
            return text;
        }, T("config.server_root")));

        changes.Add(Process(Path.Combine(apacheDir, "conf", "extra", "httpd-vhosts.conf"), apply, text =>
        {
            text = Regex.Replace(text, @"(?im)(DocumentRoot\s+)""[^""]*?[\\/]htdocs[\\/]([^""\\/]+)""",
                m => m.Groups[1].Value + "\"" + htdocs + "/" + m.Groups[2].Value + "\"");
            return text;
        }, T("config.vhosts")));

        changes.Add(Process(Path.Combine(mysqlDir, "bin", "my.ini"), apply, text =>
        {
            text = SetKey(text, "basedir", "\"" + Fwd(mysqlDir) + "\"");
            text = SetKey(text, "datadir", "\"" + Fwd(Path.Combine(mysqlDir, "data")) + "\"");
            text = SetKey(text, "tmpdir", "\"" + Fwd(Path.Combine(xampp, "tmp")) + "\"");
            text = SetKey(text, "socket", "\"" + Fwd(mysqlDir) + "/mysql.sock\"");
            text = SetKey(text, "port", _settings.MySqlPort.ToString());
            return text;
        }, T("config.mysql")));

        changes.Add(Process(Path.Combine(phpDir, "php.ini"), apply, text =>
        {
            text = SetKey(text, "extension_dir", "\"" + Path.Combine(phpDir, "ext") + "\"");
            text = SetKey(text, "error_log", "\"" + Path.Combine(phpDir, "logs", "php_error_log") + "\"");
            text = SetKey(text, "session.save_path", "\"" + Path.Combine(xampp, "tmp") + "\"");
            if (Regex.IsMatch(text, @"(?m)^\s*;?\s*ffi\.enable\s*="))
                text = Regex.Replace(text, @"(?m)^\s*;?\s*ffi\.enable\s*=.*$", "ffi.enable=true");
            else
                text = text.TrimEnd() + Environment.NewLine + "ffi.enable=true" + Environment.NewLine;
            return text;
        }, T("config.php")));

        changes.Add(Process(Path.Combine(htdocs, "config.cfg"), apply, text =>
        {
            text = Regex.Replace(text, @"(?m)^([ \t]*serverPath[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + _root.TrimEnd('\\') + "\\");
            if (!string.IsNullOrWhiteSpace(_settings.HostIp))
            {
                text = Regex.Replace(text, @"(?m)^([ \t]*hostIP-localPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + _settings.HostIp);
                text = Regex.Replace(text, @"(?m)^([ \t]*hostIP-externPlayer[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + _settings.HostIp);
            }
            return text;
        }, T("config.portal")));

        return changes;
    }

    private ConfigChange Process(string path, bool apply, Func<string, string> transform, string what)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(_settings.Language, key) : Localization.F(_settings.Language, key, args);
        if (!File.Exists(path)) return new ConfigChange { File = path, Status = "missing", Detail = T("config.file_missing") };
        string original;
        try { original = File.ReadAllText(path); }
        catch (Exception ex) { return new ConfigChange { File = path, Status = "error", Detail = ex.Message }; }

        string updated;
        try { updated = transform(original); }
        catch (Exception ex) { return new ConfigChange { File = path, Status = "error", Detail = ex.Message }; }

        if (string.Equals(original, updated, StringComparison.Ordinal))
            return new ConfigChange { File = path, Status = "up-to-date", Detail = T("config.up_to_date", what) };

        if (!apply) return new ConfigChange { File = path, Status = "would-update", Detail = what };

        try
        {
            var backup = path + ".launcher-bak";
            if (!File.Exists(backup)) File.Copy(path, backup, overwrite: false);
            File.WriteAllText(path, updated, new UTF8Encoding(false));
            return new ConfigChange { File = path, Status = "updated", Detail = T("config.updated", what, Path.GetFileName(backup)) };
        }
        catch (Exception ex)
        {
            return new ConfigChange { File = path, Status = "error", Detail = ex.Message };
        }
    }

    private static string SetKey(string text, string key, string value)
        => Regex.Replace(text, @"(?m)^([ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*)[^\r\n]*", m => m.Groups[1].Value + value);

    private static string Fwd(string path) => path.Replace('\\', '/');
}
