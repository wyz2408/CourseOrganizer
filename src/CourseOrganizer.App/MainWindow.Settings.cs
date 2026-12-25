using CourseOrganizer.App.Services;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    FrameworkElement BuildSettingsPage()
    {
        var sections = new StackPanel { Spacing = 24, MaxWidth = 820,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 0, 24, 24) };
        Border Card(UIElement child) => new() { Style = Ui.Style("ContentSurfaceStyle"),
            Padding = new Thickness(20), Child = child };
        void Section(string label, UIElement content)
        {
            var heading = Ui.Text(label, 18); heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            sections.Children.Add(Ui.Stack(heading, Card(content)));
        }
        var themes = new Grid { ColumnSpacing = 24, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 4; i++) themes.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        int themeColumn = 0;
        var options = new List<(RadioButton Button, string Value, Grid Row)>();
        string selectedTheme = ws.Settings.Theme is "Light" or "Dark" or "Scheduled" ? ws.Settings.Theme : "Default";
        bool synchronizing = false;
        var schedule = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = selectedTheme == "Scheduled" ? Visibility.Visible : Visibility.Collapsed };
        var sunrise = new TimePicker { Header = "日出", ClockIdentifier = "24HourClock",
            Time = TimeSpan.FromMinutes(ws.Settings.SunriseMinutes is >= 0 and < 1440 ? ws.Settings.SunriseMinutes : 420) };
        var sunset = new TimePicker { Header = "日落", ClockIdentifier = "24HourClock",
            Time = TimeSpan.FromMinutes(ws.Settings.SunsetMinutes is >= 0 and < 1440 ? ws.Settings.SunsetMinutes : 1140) };
        schedule.Children.Add(sunrise); schedule.Children.Add(sunset);
        void SaveTimes()
        {
            if (synchronizing) return;
            _ = Safe(() => {
                int oldSunrise = ws.Settings.SunriseMinutes, oldSunset = ws.Settings.SunsetMinutes;
                try
                {
                    int start = (int)sunrise.Time.TotalMinutes, end = (int)sunset.Time.TotalMinutes;
                    if (start == end) throw new IOException("日出与日落时间不能相同。");
                    ws.Settings.SunriseMinutes = start; ws.Settings.SunsetMinutes = end;
                    ApplyTheme(); ws.Save();
                }
                catch
                {
                    ws.Settings.SunriseMinutes = oldSunrise; ws.Settings.SunsetMinutes = oldSunset;
                    synchronizing = true;
                    try { sunrise.Time = TimeSpan.FromMinutes(oldSunrise); sunset.Time = TimeSpan.FromMinutes(oldSunset); }
                    finally { synchronizing = false; }
                    ApplyTheme(); throw;
                }
                return Task.CompletedTask;
            });
        }
        sunrise.TimeChanged += (_, _) => SaveTimes(); sunset.TimeChanged += (_, _) => SaveTimes();
        foreach (var choice in new[] { ("跟随系统", "Default", "\uE770"), ("定时", "Scheduled", "\uE121"), ("浅色", "Light", "\uE706"), ("深色", "Dark", "\uE708") })
        {
            // Separate the native radio from its label so all three elements share a center line.
            var option = new RadioButton { GroupName = "AppearanceTheme", MinWidth = 20, Width = 20,
                MinHeight = 32, Height = 32, Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center, IsChecked = selectedTheme == choice.Item2 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(option, choice.Item1);
            var row = new Grid { ColumnSpacing = 8, MinHeight = 36, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var icon = new FontIcon { Glyph = choice.Item3, FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 16, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
            var label = Ui.Text(choice.Item1); label.TextWrapping = TextWrapping.NoWrap;
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(option); Grid.SetColumn(icon, 1); row.Children.Add(icon);
            Grid.SetColumn(label, 2); row.Children.Add(label);
            var tint = new Border { Style = Ui.Style("SelectedSurfaceStyle"), Opacity = 0 };
            Grid.SetColumnSpan(tint, 3);
            row.Children.Insert(0, tint);
            row.PointerEntered += (_, _) => motion.Fade(tint, 1);
            row.PointerExited += (_, _) => motion.Fade(tint, 0);
            row.Unloaded += (_, _) => motion.Fade(tint, 0, false);
            row.Tapped += (_, _) => option.IsChecked = true;
            options.Add((option, choice.Item2, row)); Grid.SetColumn(row, themeColumn++); themes.Children.Add(row);
            option.Checked += (_, _) => {
                if (synchronizing || ws.Settings.Theme == choice.Item2) return;
                _ = Safe(() => {
                    string previous = ws.Settings.Theme;
                    try {
                        ws.Settings.Theme = choice.Item2; ApplyTheme(); ws.Save();
                        schedule.Visibility = choice.Item2 == "Scheduled" ? Visibility.Visible : Visibility.Collapsed;
                        if (schedule.Visibility == Visibility.Visible) motion.Entrance(schedule, 3, 140);
                        else motion.Stop(schedule, true);
                    }
                    catch {
                        ws.Settings.Theme = previous; ApplyTheme(); synchronizing = true;
                        try { foreach (var item in options) item.Button.IsChecked = item.Value == previous; }
                        finally { synchronizing = false; }
                        throw;
                    }
                    return Task.CompletedTask;
                });
            };
        }
        var appearanceContent = Ui.Stack(themes, schedule);
        int themeColumns = 4;
        appearanceContent.SizeChanged += (_, e) => {
            int columns = e.NewSize.Width < 320 ? 1 : e.NewSize.Width < 620 ? 2 : 4;
            if (columns != themeColumns)
            {
                themeColumns = columns;
                themes.ColumnDefinitions.Clear(); themes.RowDefinitions.Clear();
                themes.RowSpacing = 8;
                for (int i = 0; i < columns; i++) themes.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                for (int i = 0; i < (options.Count + columns - 1) / columns; i++) themes.RowDefinitions.Add(new() { Height = GridLength.Auto });
                for (int i = 0; i < options.Count; i++) { Grid.SetColumn(options[i].Row, i % columns); Grid.SetRow(options[i].Row, i / columns); }
            }
            schedule.Orientation = e.NewSize.Width < 420 ? Orientation.Vertical : Orientation.Horizontal;
        };
        Section("外观", appearanceContent);
        var data = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Left };
        var dataLabel = Ui.Text("课程资料"); dataLabel.VerticalAlignment = VerticalAlignment.Center;
        dataLabel.Margin = new Thickness(0, 0, 24, 0); data.Children.Add(dataLabel);
        data.Children.Add(ManagementButton("打开文件夹", "\uE8B7", () => { ShellService.Open(ws.Courses); return Task.CompletedTask; }));
        data.Children.Add(ManagementButton("压缩导出", "\uE896", ExportCoursesZip));
        var dataContent = new Grid(); dataContent.Children.Add(data);
        dataContent.SizeChanged += (_, e) => data.Orientation = e.NewSize.Width < 520 ? Orientation.Vertical : Orientation.Horizontal;
        Section("资料", dataContent);
        var about = new Grid { RowSpacing = 16, ColumnSpacing = 28, HorizontalAlignment = HorizontalAlignment.Left };
        about.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); about.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        about.RowDefinitions.Add(new() { Height = GridLength.Auto }); about.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var versionHeading = Ui.Text("软件版本", 16); var authorHeading = Ui.Text("软件作者", 16);
        versionHeading.FontWeight = authorHeading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var version = Ui.Text($"V{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}"); var author = Ui.Text("2408_nb & 香草馨元");
        versionHeading.VerticalAlignment = authorHeading.VerticalAlignment = VerticalAlignment.Center;
        version.VerticalAlignment = author.VerticalAlignment = VerticalAlignment.Center;
        about.Children.Add(versionHeading); Grid.SetColumn(version, 1); about.Children.Add(version);
        Grid.SetRow(authorHeading, 1); about.Children.Add(authorHeading);
        Grid.SetRow(author, 1); Grid.SetColumn(author, 1); about.Children.Add(author);
        Section("关于", about);
        var scroll = new ScrollViewer { Content = sections, HorizontalContentAlignment = HorizontalAlignment.Center,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        scroll.SizeChanged += (_, e) => sections.Width = Math.Max(0, Math.Min(820, e.NewSize.Width - 48));
        return scroll;
    }
}
