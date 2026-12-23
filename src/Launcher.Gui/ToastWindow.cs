using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Launcher.Core;

namespace Launcher.Gui;

public sealed class ToastWindow : Window
{
    private static readonly UIntPtr HitTestSubclassId = new(0x544F4153);

    private readonly DispatcherTimer _timer;
    private readonly ToastWindowEffects.SubclassProc _hitTestProc = ToastWindowEffects.HitTestSubclassProc;
    private IntPtr _hwnd;
    private bool _hitTestInstalled;

    public ToastWindow(string title, string text, bool warning = false)
    {
        Width = 380;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.None;
        Background = Brush.Parse("#0c0e13");
        try
        {
            var iconUri = new Uri($"avares://{typeof(ToastWindow).Assembly.GetName().Name}/Assets/app.png");
            using var iconStream = Avalonia.Platform.AssetLoader.Open(iconUri);
            Icon = new WindowIcon(iconStream);
        }
        catch
        {
        }

        var accent = warning ? "#ef7d7d" : "#5b93f7";
        Content = new Border
        {
            Background = Brush.Parse("#111621"),
            BorderBrush = Brush.Parse(accent),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#e7ebf2"), TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = text, FontSize = 12.5, Foreground = Brush.Parse("#a9b7cc"), TextWrapping = TextWrapping.Wrap },
                },
            },
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Close();
        };
        Opened += (_, _) =>
        {
            _timer.Start();
            ApplyNoActivate();
            InstallHitTestBypass();
            DispatcherTimer.RunOnce(PositionBottomRight, TimeSpan.FromMilliseconds(80));
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            RemoveHitTestBypass();
        };
    }

    private void ApplyNoActivate()
    {
        try
        {
            var handle = TryGetPlatformHandle();
            if (handle is not null) ToastWindowEffects.ApplyNoActivate(handle.Handle);
        }
        catch
        {
        }
    }

    private void InstallHitTestBypass()
    {
        try
        {
            var handle = TryGetPlatformHandle();
            if (handle is null) return;
            _hwnd = handle.Handle;
            _hitTestInstalled = ToastWindowEffects.InstallHitTestBypass(_hwnd, _hitTestProc, HitTestSubclassId);
        }
        catch
        {
        }
    }

    private void RemoveHitTestBypass()
    {
        if (!_hitTestInstalled || _hwnd == IntPtr.Zero) return;
        try
        {
            ToastWindowEffects.RemoveHitTestBypass(_hwnd, _hitTestProc, HitTestSubclassId);
        }
        catch
        {
        }
        _hitTestInstalled = false;
    }

    private void PositionBottomRight()
    {
        try
        {
            var screen = Screens.Primary;
            if (screen is null) return;
            var wa = screen.WorkingArea;
            var scaling = screen.Scaling <= 0 ? 1 : screen.Scaling;
            var w = (int)Math.Ceiling(Width * scaling);
            var h = (int)Math.Ceiling((Bounds.Height > 0 ? Bounds.Height : 96) * scaling);
            Position = new PixelPoint(wa.X + wa.Width - w - (int)(16 * scaling), wa.Y + wa.Height - h - (int)(16 * scaling));
        }
        catch
        {
        }
    }
}
