using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    Task CreateCourse() => semester == null ? ManageSemesters() : CourseEditor(null);
    Task EditCourse(string path) => CourseEditor(path);
    async Task CourseEditor(string? path)
    {
        if (dialogRequests > 0 || (path == null && semester == null)) return;
        // Hold the original destination while a watcher may refresh the semester selector.
        var parent = path == null ? Path.Combine(ws.Courses, semester!) : Path.GetDirectoryName(path)!;
        var stored = path == null ? new CourseStyle() : ws.Style(path);
        var name = new TextBox { Header = "课程名称", Text = path == null ? "" : Path.GetFileName(path) };
        var teacher = new TextBox { Header = "授课老师", PlaceholderText = "选填", Text = stored.Teacher ?? "" };
        var credits = new TextBox { Header = "学分", PlaceholderText = "选填", Text = stored.Credits?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "" };
        var metadata = new Grid { ColumnSpacing = 12 };
        metadata.ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star) });
        metadata.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        metadata.Children.Add(teacher); Grid.SetColumn(credits, 1); metadata.Children.Add(credits);
        decimal? creditValue = null;
        var icons = new ComboBox { Header = "课程图标", ItemsSource = CourseIcons.All,
            ItemTemplate = Ui.DataTemplate("CourseIconOptionTemplate"),
            SelectedItem = CourseIcons.Resolve(stored.Icon), HorizontalAlignment = HorizontalAlignment.Stretch };
        string chosenColor = stored.Color;
        var glyph = new FontIcon { Glyph = CourseIcons.Resolve(stored.Icon).Glyph, FontSize = 28,
            FontFamily = new FontFamily("Segoe Fluent Icons"), Foreground = Ui.Color(chosenColor) };
        var previewName = Ui.Text(path == null ? "新课程" : Path.GetFileName(path), 18);
        previewName.VerticalAlignment = VerticalAlignment.Center; previewName.MaxWidth = 270;
        var preview = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        preview.Children.Add(glyph); preview.Children.Add(previewName);
        var colors = new Grid { ColumnSpacing = 8, RowSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        for (int i = 0; i < 5; i++) colors.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        colors.RowDefinitions.Add(new() { Height = GridLength.Auto }); colors.RowDefinitions.Add(new() { Height = GridLength.Auto });
        string[] palette = ["#2876C8", "#2F8C87", "#39854A", "#9B7626", "#C5652A", "#C74747", "#AA4784", "#7655B5", "#596E99", "#626B77"];
        string[] colorNames = ["蓝色", "青色", "绿色", "金色", "橙色", "红色", "玫红", "紫色", "灰蓝", "灰色"];
        int colorIndex = 0;
        foreach (var hex in palette)
        {
            var swatch = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
                Background = Ui.Color(hex), Margin = new Thickness(3), Tag = hex };
            var colorName = colorNames[Array.IndexOf(palette, hex)];
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(swatch, colorName);
            ToolTipService.SetToolTip(swatch, colorName);
            var colorButton = Ui.Button(colorName, () => { chosenColor = hex; glyph.Foreground = Ui.Color(hex); });
            colorButton.Content = swatch; colorButton.Height = 48; colorButton.Padding = new Thickness(4);
            colorButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            colorButton.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            colorButton.BorderThickness = new Thickness(0);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(colorButton, colorName);
            ToolTipService.SetToolTip(colorButton, colorName);
            Grid.SetColumn(colorButton, colorIndex % 5); Grid.SetRow(colorButton, colorIndex / 5);
            colors.Children.Add(colorButton); colorIndex++;
        }
        var picker = new ColorPicker { IsAlphaEnabled = false, IsHexInputVisible = false,
            IsColorChannelTextInputVisible = false, IsColorSliderVisible = true,
            Color = ((SolidColorBrush)Ui.Color(chosenColor)).Color, MinWidth = 280 };
        picker.ColorChanged += (_, e) => { chosenColor = $"#{e.NewColor.R:X2}{e.NewColor.G:X2}{e.NewColor.B:X2}"; glyph.Foreground = Ui.Color(chosenColor); };
        var customColor = Ui.Button("更多颜色", () => { });
        customColor.Flyout = new Flyout { Content = picker };
        icons.SelectionChanged += (_, _) => { if (icons.SelectedItem is CourseIcon selected) glyph.Glyph = selected.Glyph; };
        name.TextChanged += (_, _) => previewName.Text = string.IsNullOrWhiteSpace(name.Text) ? "新课程" : name.Text;
        var error = Ui.Text(""); error.Foreground = Ui.Color("#C74747");
        var content = Ui.Stack(new Border { Style = Ui.Style("ContentSurfaceStyle"), Padding = new Thickness(18), Child = preview },
            name, metadata, icons, Ui.Text("图标颜色"), colors, customColor, error);
        content.MinWidth = 360;
        var dialog = Dialog(path == null ? "新建课程" : "编辑课程", new ScrollViewer { Content = content, MaxHeight = 540, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, "保存");
        dialog.PrimaryButtonClick += (_, e) => {
            try {
                creditValue = null;
                if (!string.IsNullOrWhiteSpace(credits.Text))
                {
                    if (!decimal.TryParse(credits.Text.Trim(), System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign,
                        System.Globalization.CultureInfo.CurrentCulture, out var value) || value < 0)
                        throw new IOException("学分须为不小于 0 的数字。");
                    creditValue = value;
                }
                var valid = PathGuard.Name(name.Text);
                var target = Path.Combine(parent, valid);
                if (PathGuard.Exists(target) && !string.Equals(target, path, StringComparison.OrdinalIgnoreCase)) throw new IOException("已存在同名课程，请换一个名称。");
            }
            catch (Exception ex) { e.Cancel = true; error.Text = ex.Message; }
        };
        if (await ShowDialogAsync(dialog) != ContentDialogResult.Primary) return;
        string courseName = PathGuard.Name(name.Text), icon = ((CourseIcon)icons.SelectedItem).Id;
        string teacherName = teacher.Text.Trim();
        await Mutate(async () => {
            var destination = path == null ? await engine.CreateFolder(parent, courseName)
                : courseName == Path.GetFileName(path) ? path : await engine.Rename(path, courseName);
            ws.Style(destination, new CourseStyle(icon, chosenColor, teacherName, creditValue));
        });
    }
}
