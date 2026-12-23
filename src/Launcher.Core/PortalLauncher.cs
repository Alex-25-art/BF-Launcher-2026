using System.Diagnostics;

namespace Launcher.Core;

public static class PortalLauncher
{
    public static bool OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool OpenInAppWindow(string url)
    {
        var exe = FindBrowser();
        if (exe is null) return false;
        try
        {
            var profile = AppPaths.PortalProfileDirectory;
            Directory.CreateDirectory(profile);
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--app=\"" + url + "\" --user-data-dir=\"" + profile + "\" --window-size=1280,860 --no-first-run --no-default-browser-check",
                UseShellExecute = false,
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string? FindBrowser()
    {
        var candidates = new List<string>();
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var root in new[] { pf86, pf, local })
        {
            if (string.IsNullOrEmpty(root)) continue;
            candidates.Add(Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe"));
            candidates.Add(Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe"));
        }
        return candidates.FirstOrDefault(File.Exists);
    }
}
