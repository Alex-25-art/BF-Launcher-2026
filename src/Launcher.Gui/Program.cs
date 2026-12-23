using Avalonia;

namespace Launcher.Gui;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var elevated = ElevatedTasks.TryRun(args);
        if (elevated >= 0) return elevated;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
