using CourseOrganizer.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace CourseOrganizer.App.Views;

/// <summary>Neutral course label, independent course-color glyph, system-accent selection/drop
/// marks.</summary>
public sealed class NavigationItemView : Grid
{
    readonly MotionService motion;
    readonly Border selectedSurface = new() { Style = Ui.Style("SelectedSurfaceStyle"), Opacity = 0 };
    readonly Border indicator = new() { Style = Ui.Style("SelectionIndicatorStyle"), Opacity = 0 };
    readonly Border drop = new() { Style = Ui.Style("DropIndicatorStyle"), Opacity = 0 };
    readonly TextBlock icon = new() { FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 18 };
    readonly TextBlock label = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    bool selected;
    public Button Button { get; }
    public string Path { get; }
    public NavigationItemView(string path, string name, string glyph, Brush? color, Action clicked,
                              MotionService motion, bool fontIcon = false, bool compact = false)
    {
        this.motion = motion;
        Path = path;
        var content = new Grid { ColumnSpacing = 10 };
        content.ColumnDefinitions.Add(new() { Width = new GridLength(20) });
        content.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        icon.VerticalAlignment = label.VerticalAlignment = VerticalAlignment.Center;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Text = glyph;
        if (fontIcon)
            icon.FontFamily = new FontFamily("Segoe Fluent Icons");
        if (color != null)
            icon.Foreground = color;
        label.Text = name;
        Grid.SetColumn(label, 1);
        content.Children.Add(icon);
        content.Children.Add(label);
        Button = Ui.Button(name, clicked);
        Button.Content = content;
        Button.Style = Ui.Style("NavButtonStyle");
        if (compact)
        {
            Width = 40;
            Button.MinWidth = 0; Button.Width = 40;
            content.ColumnSpacing = 0;
            content.ColumnDefinitions[1].Width = new GridLength(0);
            label.Visibility = Visibility.Collapsed;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Button.Padding = new Thickness(10, 8, 10, 8);
        }
        AutomationProperties.SetName(Button, name);
        ToolTipService.SetToolTip(Button, name);
        Children.Add(selectedSurface);
        Children.Add(Button);
        Children.Add(indicator);
        Children.Add(drop);
    }
    public void Update(string name, string glyph, Brush? color)
    {
        label.Text = name;
        icon.Text = glyph;
        if (color != null)
            icon.Foreground = color;
        AutomationProperties.SetName(Button, name);
        ToolTipService.SetToolTip(Button, name);
    }
    public void Select(bool value, bool animate = true)
    {
        if (selected == value)
            return;
        selected = value;
        AutomationProperties.SetItemStatus(Button, value ? "已选中" : "");
        motion.Fade(indicator, value ? 1 : 0, animate);
        motion.Fade(selectedSurface, value ? 1 : 0, animate);
    }
    public void HighlightDrop(bool value) => drop.Opacity = value ? 1 : 0; // No drag latency or layout shift.
    public void Release()
    {
        motion.Stop(indicator);
        motion.Stop(selectedSurface);
    }
}
