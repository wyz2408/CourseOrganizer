using CourseOrganizer.App.Views;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
using Microsoft.UI.Dispatching;
using System.Runtime.InteropServices;
namespace CourseOrganizer.App.Services;

/// <summary>One Mica base; theme resources own surfaces. Native flyouts retain their default
/// Acrylic.</summary>
public sealed class AppearanceService : IDisposable
{
    readonly Window window;
    readonly FrameworkElement root;
    readonly UISettings system = new();
    readonly AccessibilitySettings accessibility = new();
    readonly TextBlock primary = new() { Style = Ui.Style("PrimaryTextStyle") };
    readonly TextBlock secondary = new() { Style = Ui.Style("SecondaryTextStyle") };
    readonly Border hover = new() { Style = Ui.Style("CaptionHoverProbeStyle") };
    readonly Border pressed = new() { Style = Ui.Style("CaptionPressedProbeStyle") };
    readonly DispatcherQueueTimer settingsTimer;
    PaletteStamp? lastStamp;
    bool disposed, paletteQueued;
    readonly record struct PaletteStamp(bool HighContrast, Windows.UI.Color Foreground,
                                        Windows.UI.Color Background, Windows.UI.Color Accent);
    public static MicaBackdrop CreateBackdrop() => new() { Kind = MicaKind.Base };

    public AppearanceService(Window window, Grid root)
    {
        this.window = window;
        this.root = root;
        // Live theme probes resolve against this window, including a manually selected theme.
        var probes = new Grid { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        probes.Children.Add(primary);
        probes.Children.Add(secondary);
        probes.Children.Add(hover);
        probes.Children.Add(pressed);
        root.Children.Add(probes);
        root.ActualThemeChanged += ThemeChanged;
        // These WinRT change events depend on UWP infrastructure on some desktop systems.
        // Read the supported properties instead; XAML still updates its own theme resources.
        settingsTimer = root.DispatcherQueue.CreateTimer();
        settingsTimer.Interval = TimeSpan.FromSeconds(1);
        settingsTimer.IsRepeating = true;
        settingsTimer.Tick += CheckSystemPalette;
        window.Activated += WindowActivated;
        settingsTimer.Start();
        QueuePalette();
    }
    void ThemeChanged(FrameworkElement sender, object args) => QueuePalette();
    void WindowActivated(object sender, WindowActivatedEventArgs args) => QueuePalette();
    void CheckSystemPalette(DispatcherQueueTimer sender, object args)
    {
        if (disposed)
            return;
        try
        {
            var stamp = new PaletteStamp(accessibility.HighContrast,
                system.GetColorValue(UIColorType.Foreground),
                system.GetColorValue(UIColorType.Background),
                system.GetColorValue(UIColorType.Accent));
            if (lastStamp != stamp)
            {
                lastStamp = stamp;
                QueuePalette();
            }
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine($"读取系统主题状态失败：{ex}");
        }
    }
    void QueuePalette()
    {
        if (disposed || paletteQueued)
            return;
        paletteQueued = true;
        if (!root.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            paletteQueued = false;
            if (disposed)
                return;
            try
            {
                ApplyPalette();
            }
            catch (COMException ex)
            {
                // Native caption buttons remain available if an optional color update fails.
                System.Diagnostics.Debug.WriteLine($"更新标题栏颜色失败：{ex}");
            }
        }))
            paletteQueued = false;
    }
    void ApplyPalette()
    {
        var bar = window.AppWindow.TitleBar;
        if (accessibility.HighContrast)
        {
            bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = null;
            bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = null;
            bar.ButtonHoverBackgroundColor = bar.ButtonPressedBackgroundColor = null;
            bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = null;
            return;
        }
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = (primary.Foreground as SolidColorBrush)?.Color;
        bar.ButtonInactiveForegroundColor = (secondary.Foreground as SolidColorBrush)?.Color;
        bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = bar.ButtonForegroundColor;
        bar.ButtonHoverBackgroundColor = (hover.Background as SolidColorBrush)?.Color;
        bar.ButtonPressedBackgroundColor = (pressed.Background as SolidColorBrush)?.Color;
    }
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        settingsTimer.Stop();
        settingsTimer.Tick -= CheckSystemPalette;
        window.Activated -= WindowActivated;
        root.ActualThemeChanged -= ThemeChanged;
    }
}
