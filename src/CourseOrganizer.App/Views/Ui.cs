using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation;
namespace CourseOrganizer.App.Views;
public static class Ui
{
    public static Button Button(string text, Action action)
    {
        var b = new Button { Content = text, UseSystemFocusVisuals = true, CornerRadius = new CornerRadius(6) };
        b.Resources["ButtonBackgroundDisabled"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        b.Resources["ButtonBorderBrushDisabled"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        AttachPressFeedback(b);
        b.Click += (_, _) => action();
        return b;
    }
    public static MenuFlyoutItem Menu(string text, Action action)
    {
        var m = new MenuFlyoutItem { Text = text };
        m.Click += (_, _) => action();
        return m;
    }
    public static StackPanel Stack(params UIElement[] elements)
    {
        var s = new StackPanel { Spacing = 12 };
        foreach (var e in elements)
            s.Children.Add(e);
        return s;
    }
    public static TextBlock Text(string t, int size = 14) => new() { Text = t, FontSize = size,
                                                                     TextWrapping = TextWrapping.Wrap };
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> feedback = new();
    public static void AttachPressFeedback(Control control)
    {
        if (feedback.TryGetValue(control, out _)) return;
        feedback.Add(control, new object());
        control.UseSystemFocusVisuals = true;
        // Native templates own hover, selection and keyboard focus. Only add immediate press contrast.
        void Reset() => control.Opacity = 1;
        control.PointerPressed += (_, _) => { if (control.IsEnabled) control.Opacity = .82; };
        control.PointerReleased += (_, _) => Reset();
        control.PointerExited += (_, _) => Reset();
        control.PointerCanceled += (_, _) => Reset();
        control.PointerCaptureLost += (_, _) => Reset();
        control.Unloaded += (_, _) => Reset();
    }
    public static Brush Color(string value)
    {
        if (value.Length != 7 || value[0] != '#' ||
            !uint.TryParse(value[1..], System.Globalization.NumberStyles.HexNumber, null, out var n))
            throw new IOException("颜色配置无效。");
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255, (byte)(n >> 16), (byte)(n >> 8), (byte)n));
    }
    public static Grid DetailHeader()
    {
        var g = new Grid { Padding = new Thickness(4, 8, 4, 8), ColumnSpacing = 12 };
        foreach (var size in new[] { double.NaN, 64d, 84d, 132d })
            g.ColumnDefinitions.Add(new() { Width = double.IsNaN(size) ? new GridLength(1, GridUnitType.Star)
                                                                       : new GridLength(size) });
        var names = new[] { "名称", "类型", "大小", "修改日期" };
        for (int i = 0; i < 4; i++)
        {
            var t = Text(names[i], 12);
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return g;
    }

    static T RequiredResource<T>(string key) where T : class
    {
        try
        {
            return Application.Current.Resources[key] as T
                ?? throw new InvalidOperationException($"资源不存在或类型不匹配：{key}（需要 {typeof(T).Name}）。");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"无法加载界面资源：{key}。", ex);
        }
    }
    public static Style Style(string key) => RequiredResource<Style>(key);
    public static DataTemplate DataTemplate(string key) => RequiredResource<DataTemplate>(key);
    public static Button IconButton(string name, string glyph, Action action)
    {
        var b = Button(name, action);
        b.Style = Style("IconButtonStyle");
        b.Content = new FontIcon { Glyph = glyph, FontSize = 16, FontFamily = new FontFamily("Segoe Fluent Icons") };
        AutomationProperties.SetName(b, name);
        ToolTipService.SetToolTip(b, name);
        return b;
    }
    public static PathIcon SidebarIcon(bool expand)
    {
        // Filled line outlines inherit the button foreground in both themes.
        var geometry = new GeometryGroup { FillRule = FillRule.Nonzero };
        void Bar(double x, double y, double width, double height) => geometry.Children.Add(
            new RectangleGeometry { Rect = new Windows.Foundation.Rect(x, y, width, height) });
        Bar(0, 0, 20, 1.5); Bar(0, 14.5, 20, 1.5);
        Bar(0, 0, 1.5, 16); Bar(18.5, 0, 1.5, 16); Bar(6, 0, 1.5, 16);
        var arrow = new PathGeometry();
        var points = expand
            ? new Windows.Foundation.Point[] { new(10, 4), new(14, 8), new(10, 12), new(10, 10), new(12, 8), new(10, 6) }
            : new Windows.Foundation.Point[] { new(15, 4), new(11, 8), new(15, 12), new(15, 10), new(13, 8), new(15, 6) };
        var figure = new PathFigure { StartPoint = points[0], IsClosed = true, IsFilled = true };
        foreach (var point in points.Skip(1)) figure.Segments.Add(new LineSegment { Point = point });
        arrow.Figures.Add(figure); geometry.Children.Add(arrow);
        return new PathIcon { Data = geometry, Width = 20, Height = 16 };
    }
    public static FrameworkElement? FindNamed(DependencyObject parent, string name)
    {
        if (parent is FrameworkElement element && element.Name == name)
            return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var found = FindNamed(VisualTreeHelper.GetChild(parent, i), name);
            if (found != null)
                return found;
        }
        return null;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> rounded = new();
    public static void RoundItem(Control container)
    {
        if (!rounded.TryGetValue(container, out _))
        {
            rounded.Add(container, new object());
            container.Loaded += (_, _) => RoundItem(container);
        }
        container.CornerRadius = new CornerRadius(10);
        void Visit(DependencyObject node)
        {
            if (node is Microsoft.UI.Xaml.Controls.Primitives.ListViewItemPresenter presenter)
            { presenter.CornerRadius = new CornerRadius(10); return; }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i));
        }
        Visit(container);
    }
    public static ContentDialog Dialog(XamlRoot root, ElementTheme theme, string title, object content,
                                       string primary = "确定", string close = "取消")
    {
        if (content is FrameworkElement element)
            element.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new ContentDialog { Title = title,
                                   Content = content,
                                   PrimaryButtonText = primary,
                                   CloseButtonText = close,
                                   XamlRoot = root,
                                   RequestedTheme = theme,
                                   DefaultButton = string.IsNullOrEmpty(primary) ? ContentDialogButton.Close : ContentDialogButton.Primary,
                                   Style = Style("DialogStyle") };
    }

    public static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
