using CourseOrganizer.Core;
using Microsoft.UI.Xaml;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly DispatcherTimer themeTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    void StartThemeClock()
    {
        themeTimer.Tick += (_, _) => { if (!closed && ws != null && ws.Settings.Theme == "Scheduled") ApplyTheme(); };
        Activated += (_, _) => { if (!closed && ws != null && ws.Settings.Theme == "Scheduled") ApplyTheme(); };
        if (ws.Settings.Theme == "Scheduled") themeTimer.Start();
    }
    void ApplyTheme()
    {
        var theme = ws.Settings.Theme switch {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            "Scheduled" => ThemeSchedule.IsLight(DateTime.Now.TimeOfDay, ws.Settings.SunriseMinutes, ws.Settings.SunsetMinutes)
                ? ElementTheme.Light : ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        if (root.RequestedTheme != theme) root.RequestedTheme = theme;
        if (ws.Settings.Theme == "Scheduled") themeTimer.Start(); else themeTimer.Stop();
    }
}
