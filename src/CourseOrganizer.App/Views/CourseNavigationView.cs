using CourseOrganizer.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
namespace CourseOrganizer.App.Views;

/// <summary>Only first-level folders; retained across refreshes so expansion is not destroyed
/// mid-animation.</summary>
public sealed class CourseNavigationView : StackPanel
{
    readonly MotionService motion;
    readonly Grid clipHost = new() { Height = 0, Visibility = Visibility.Collapsed };
    readonly ListView folders = new() { SelectionMode = ListViewSelectionMode.None, MaxHeight = 220,
                                        ItemContainerStyle = Ui.Style("NavigationListItemStyle") };
    readonly Dictionary<string, NavigationItemView> folderViews = new(StringComparer.OrdinalIgnoreCase);
    readonly FontIcon chevron = new() { Glyph = "\uE76C", FontSize = 12 };
    readonly RotateTransform turn = new();
    readonly Button arrow;
    bool open;
    string[] folderOrder = [];
    public NavigationItemView Header { get; }
    public string Path { get; }
    public CourseNavigationView(string path, string name, string glyph, Brush color, bool expanded,
                                MotionService motion, Action clicked, Action<bool> expansionChanged)
    {
        Path = path;
        this.motion = motion;
        Spacing = 2;
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new() { Width = new GridLength(28) });
        headerGrid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        Header = new(path, name, glyph, color, clicked, motion);
        arrow = Ui.Button("展开课程文件夹", () =>
                                            {
                                                SetExpanded(!open, true);
                                                expansionChanged(open);
                                            });
        chevron.RenderTransformOrigin = new Point(.5, .5);
        chevron.RenderTransform = turn;
        arrow.Content = chevron;
        arrow.Style = Ui.Style("IconButtonStyle");
        arrow.Width = arrow.MinWidth = 28;
        Grid.SetColumn(Header, 1);
        headerGrid.Children.Add(arrow);
        headerGrid.Children.Add(Header);
        Children.Add(headerGrid);
        clipHost.Margin = new Thickness(28, 0, 0, 0);
        clipHost.SizeChanged += (_, _) => clipHost.Clip =
            new RectangleGeometry { Rect = new Rect(0, 0, clipHost.ActualWidth,
                                                    Math.Max(0, clipHost.ActualHeight)) };
        clipHost.Children.Add(folders);
        Children.Add(clipHost);
        ScrollViewer.SetHorizontalScrollBarVisibility(folders, ScrollBarVisibility.Disabled);
        SetExpanded(expanded, false);
    }
    public void SyncFolders(string[] paths, Func<string, NavigationItemView> create, string? current)
    {
        bool structureChanged = !paths.SequenceEqual(folderOrder, StringComparer.OrdinalIgnoreCase);
        if (structureChanged)
        {
            foreach (var removed in folderViews.Keys.Except(paths, StringComparer.OrdinalIgnoreCase)
                         .ToArray())
            {
                folderViews[removed].Release();
                folderViews.Remove(removed);
            }
            folders.Items.Clear();
            folderOrder = paths.ToArray();
            foreach (var path in paths)
            {
                if (!folderViews.TryGetValue(path, out var view))
                    folderViews[path] = view = create(path);
                folders.Items.Add(view);
            }
            // A watcher update may change height. Settle it without restarting the expansion animation.
            SetExpanded(open, false);
        }
        arrow.IsEnabled = paths.Length > 0;
        chevron.Opacity = arrow.IsEnabled ? 1 : .3;
        SelectFolder(current);
    }
    public void SelectFolder(string? current)
    {
        foreach (var (path, view) in folderViews)
            view.Select(current == path ||
                        current != null && CourseOrganizer.Core.PathGuard.Under(current, path));
    }
    void SetExpanded(bool value, bool animate)
    {
        open = value;
        motion.Rotate(chevron, turn, open ? 90 : 0, animate);
        AutomationProperties.SetName(arrow, open ? "收起课程文件夹" : "展开课程文件夹");
        ToolTipService.SetToolTip(arrow, open ? "收起文件夹" : "展开文件夹");
        var height = Math.Min(220, folders.Items.Count * 40d);
        // Fixed inner size prevents rows reflowing while the clipping viewport changes height.
        folders.Height = height;
        clipHost.Visibility = Visibility.Visible;
        void Settled()
        {
            clipHost.Height = open ? height : 0;
            clipHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }
        if (animate)
            motion.Length(clipHost, false, open ? height : 0, Settled);
        else
        {
            motion.Stop(clipHost);
            Settled();
        }
    }
    public void Release()
    {
        motion.Stop(clipHost);
        motion.Stop(chevron);
        Header.Release();
        foreach (var view in folderViews.Values)
            view.Release();
    }
}
