using System.Text.Json;
using Launcher.Core;

namespace Launcher.Gui;

internal static class ElevatedTasks
{
    public static int TryRun(string[] args)
    {
        string? task = null;
        string? rootArg = null;
        string? service = null;
        string? resultFile = null;
        var pid = 0;
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--task" && i + 1 < args.Length) task = args[++i];
            else if (a == "--root" && i + 1 < args.Length) rootArg = args[++i];
            else if (a == "--service" && i + 1 < args.Length) service = args[++i];
            else if (a == "--result" && i + 1 < args.Length) resultFile = args[++i];
            else if (a == "--pid" && i + 1 < args.Length) int.TryParse(args[++i], out pid);
        }
        if (string.IsNullOrEmpty(task)) return -1;

        var ok = false;
        var message = "";
        try
        {
            switch (task)
            {
                case "firewall":
                {
                    var settings = SettingsStore.Load();
                    var root = string.IsNullOrWhiteSpace(rootArg) ? ProfileCatalog.GuessRoot(settings) : rootArg;
                    var profile = string.IsNullOrWhiteSpace(root) ? null : ProfileCatalog.Detect(root, settings);
                    if (profile is null)
                    {
                        ok = false;
                        message = "profile not found";
                    }
                    else
                    {
                        var result = DiagnosticsService.EnsureFirewallRulesAsync(profile).GetAwaiter().GetResult();
                        ok = result.Ok;
                        message = result.Message;
                    }
                    break;
                }
                case "stop-service":
                {
                    var result = DiagnosticsService.StopForeignMysqlAsync(pid, service ?? "").GetAwaiter().GetResult();
                    ok = result.Ok;
                    message = result.Message;
                    break;
                }
                case "kill-pid":
                {
                    var result = DiagnosticsService.StopForeignMysqlAsync(pid, "").GetAwaiter().GetResult();
                    ok = result.Ok;
                    message = result.Message;
                    break;
                }
                default:
                    return -1;
            }
        }
        catch (Exception ex)
        {
            ok = false;
            message = ex.Message;
        }

        if (!string.IsNullOrEmpty(resultFile))
        {
            try
            {
                File.WriteAllText(resultFile, JsonSerializer.Serialize(new { ok, message }));
            }
            catch
            {
            }
        }
        return ok ? 0 : 1;
    }
}
