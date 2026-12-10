using System.Runtime.CompilerServices;
using CourseOrganizer.App.Services;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly ConditionalWeakTable<FrameworkElement, object> animatedCards = new();
    readonly List<WeakReference<NavigationItemView>> dropViews = new();
    long BeginNavigation()
    {
        loadCts?.Cancel(); searchCts?.Cancel();
        ++refreshVersion;
        ++semesterRefreshVersion;
        ++managementVersion;
        semesterEditor.Visibility = Visibility.Collapsed;
        motion.CancelConnected();
        motion.Stop(body, true);
        return ++navigationVersion;
    }
    void ResetSearchForNavigation()
    {
        suppressSearch = true;
        try
        {
            searchCts?.Cancel();
            search.Text = "";
            extension.Text = "";
            scope.SelectedIndex = 3;
            searchSemester = null;
        }
        finally
        {
            suppressSearch = false;
        }
    }
    void ToggleSidebar()
    {
        sidebarOpen = !sidebarOpen;
        var target = sidebarOpen ? Math.Clamp(ws.Settings.Sidebar, 220, 420) : 56;
        sidebar.Visibility = sidebarOpen ? Visibility.Visible : Visibility.Collapsed;
        sidebarRail.Visibility = sidebarOpen ? Visibility.Collapsed : Visibility.Visible;
        if (sidebarOpen) sidebar.Width = target;
        motion.Length(sidebarHost, true, target, () => sidebarHost.Width = target);
    }
    void AttachCardMotion(FrameworkElement container)
    {
        if (animatedCards.TryGetValue(container, out _))
            return;
        animatedCards.Add(container, new object());
        if (container is Control rounded) { Ui.RoundItem(rounded); rounded.Loaded += (_, _) => Ui.RoundItem(rounded); }
        if (container is Control pressedControl) Ui.AttachPressFeedback(pressedControl);
        // Keep the colored outline aligned with the native background and clipping bounds.
        // Native hover/press states and opacity feedback provide feedback without translating it.
        container.Unloaded += (_, _) =>
        {
            if (container is ContentControl control &&
                control.ContentTemplateRoot is FrameworkElement content)
            {
                motion.Stop(content, true);
                content.RenderTransform = null;
            }
        };
    }
    (UIElement? Icon, UIElement? Title) CardElements(string path)
    {
        var card = courseCards.FirstOrDefault(c => c.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (card == null || overview.ContainerFromItem(card) is not FrameworkElement container)
            return (null, null);
        return (Ui.FindNamed(container, "CourseIcon"), Ui.FindNamed(container, "CourseName"));
    }
    void SetHeaderIcon()
    {
        heroIcon.Visibility = course == null || IsSearching ? Visibility.Collapsed
                                                                                        : Visibility.Visible;
        if (course != null)
        {
            var style = ws.Style(course);
            heroIcon.Text = CourseIcons.Resolve(style.Icon).Glyph;
            heroIcon.Foreground = Ui.Color(style.Color);
        }
    }
    void CompleteNavigationMotion(long ticket, string? sharedPath, bool returning, bool shared)
    {
        if (closed || ticket != navigationVersion)
            return;
        if (!shared || !returning)
            motion.Entrance(body);
        else
        {
            // Never animate a parent of a connected destination. Only a small number of realized peer cards
            // fade in.
            int animated = 0;
            foreach (var card in courseCards)
            {
                if (card.Path == sharedPath)
                    continue;
                if (overview.ContainerFromItem(card) is
                    ContentControl { ContentTemplateRoot : FrameworkElement content })
                {
                    motion.Entrance(content);
                    if (++animated == 12)
                        break;
                }
            }
        }
        if (!shared || sharedPath == null)
            return;
        if (returning)
        {
            var item = courseCards.FirstOrDefault(
                c => c.Path.Equals(sharedPath, StringComparison.OrdinalIgnoreCase));
            if (item != null)
                overview.ScrollIntoView(item, ScrollIntoViewAlignment.Default);
        }
        motion.StartConnectedAfterLayout(root, () => returning ? CardElements(sharedPath) : (heroIcon, title),
                                         () => !closed && navigationVersion == ticket &&
                                               !IsSearching);
    }
    async Task UndoWithFeedback()
    {
        await Mutate(() => engine.Undo());
        Info("已撤销最近一步操作。");
    }
    void EndDragFeedback()
    {
        draggedPaths = [];
        ClearDropHighlights();
    }
    void ClearDropHighlights()
    {
        HighlightFileDrop(null);
        foreach (var weak in dropViews.ToArray())
            if (weak.TryGetTarget(out var view))
                view.HighlightDrop(false);
            else
                dropViews.Remove(weak);
    }
}
