using System.Text;

namespace Launcher.Core;

public static class DiagnosticsReportText
{
    public static string Build(DiagnosticReport report, Profile? profile, LauncherSettings settings)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BF-Portable Launcher — diagnostic report");
        sb.AppendLine("Time: " + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("Profile: " + (profile?.Id ?? "?") + " — " + (profile?.Title ?? ""));
        sb.AppendLine("Root: " + (profile?.Root ?? settings.RootPath));
        sb.AppendLine("Language: " + settings.Language);
        sb.AppendLine();
        var net = report.Network;
        sb.AppendLine("Network:");
        sb.AppendLine("  Primary IP: " + net.PrimaryIp);
        sb.AppendLine("  Adapters: " + string.Join("; ", net.Adapters.Select(a => a.Name + "=" + a.Ip)));
        if (profile?.Id == "2025")
        {
            sb.AppendLine("  Redirector/DNS: ServerIP/ip_host=" + net.ConfigLocalIp + "/" + net.ConfigExternIp + ", matches=" + net.IpMatches);
            sb.AppendLine("  serverPath: " + net.ServerPath + ", matches=" + net.ServerPathOk);
        }
        else
        {
            sb.AppendLine("  config.cfg IP: local=" + net.ConfigLocalIp + ", extern=" + net.ConfigExternIp + ", matches=" + net.IpMatches);
            sb.AppendLine("  serverPath: " + net.ServerPath + ", matches=" + net.ServerPathOk);
        }
        sb.AppendLine("  Firewall rules: " + net.FirewallRulesOk);
        sb.AppendLine();
        sb.AppendLine("Ports:");
        foreach (var p in report.Ports)
        {
            var state = !p.InUse ? "free" : p.IsOurs ? "ours" : (p.IsUnknownOwner ? "busy-unknown" : "foreign");
            sb.Append("  ").Append(p.Port).Append("  ").Append(state).Append("  ").Append(p.ServiceLabel);
            if (p.IsRcon) sb.Append(" (RCON)");
            if (p.InUse)
            {
                sb.Append("  PID=").Append(p.Pid);
                if (p.ProcessName.Length > 0) sb.Append("  ").Append(p.ProcessName).Append(".exe");
                if (p.ProcessPath.Length > 0) sb.Append("  ").Append(p.ProcessPath);
            }
            sb.AppendLine();
        }
        sb.AppendLine();
        var m = report.Mysql;
        sb.AppendLine("MySQL:");
        sb.AppendLine("  Port: " + m.Port + ", open=" + m.PortOpen);
        sb.AppendLine("  Login: checked=" + m.LoginChecked + ", ok=" + m.LoginOk + ", message=" + m.Message);
        sb.AppendLine("  Error log: " + m.ErrorLogPath);
        sb.AppendLine(m.ErrorLogTail.Length > 0 ? m.ErrorLogTail : "(empty)");
        if (profile is not null)
        {
            var botDefs = profile.Services.Where(s => s.IsBotServer).OrderBy(s => s.Order).ToList();
            if (botDefs.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Bot mods:");
                foreach (var def in botDefs)
                {
                    if (def.BotMod is null)
                    {
                        sb.AppendLine("  " + def.Id + ": (no mod.json manifest)");
                        continue;
                    }
                    var installed = BotModCatalog.IsInstalled(profile.Root, def.BotMod);
                    var line = "  " + def.Id + ": " + def.BotMod.Display + " | kind=" + def.BotMod.Kind + " | installed=" + installed;
                    if (def.BotMod.Kind == "loader")
                    {
                        var loaded = BotModCatalog.CheckLoaded(profile.Root, def);
                        line += " | loaded=" + (loaded.Length > 0 ? loaded : "unknown");
                    }
                    sb.AppendLine(line);
                }
            }
        }
        return sb.ToString();
    }
}
