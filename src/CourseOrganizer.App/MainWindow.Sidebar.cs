using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    bool preferExpanded = true;
    double SidebarLimit => layout.ActualWidth <= 0 ? 420 : Math.Clamp(layout.ActualWidth - 406, 220, 420);

    void ToggleSidebar()
    {
        preferExpanded = !sidebarOpen;
        ApplySidebar(true);
    }

    void ApplySidebar(bool animate)
    {
        bool open = preferExpanded;
        if (!animate && layout.ActualWidth > 0)
            open &= layout.ActualWidth >= (sidebarOpen ? 620 : 656);
        sidebarOpen = open;
        double target = open ? Math.Clamp(ws.Settings.Sidebar, 220, SidebarLimit) : 56;
        sidebar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        sidebarRail.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (open) sidebar.Width = target;
        if (animate) motion.Length(sidebarHost, true, target, () => sidebarHost.Width = target);
        else
        {
            motion.Stop(sidebarHost);
            sidebarHost.Width = target;
        }
    }

    void BuildCompactSidebar()
    {
        sidebarRail.Padding = new Thickness(8, 8, 8, 12);
        sidebarRail.RowDefinitions.Add(new() { Height = GridLength.Auto });
        sidebarRail.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        sidebarRail.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var expand = Ui.IconButton("展开边栏", "\uE76C", ToggleSidebar);
        expand.Content = Ui.SidebarIcon(true);
        var semesterPicker = Ui.IconButton("学期", "\uE8F5", () => { });
        var semesterMenu = new MenuFlyout();
        semesterMenu.Opening += (_, _) => {
            semesterMenu.Items.Clear();
            if (semesters.Items.Count == 0)
                semesterMenu.Items.Add(Ui.Menu("新建学期", () => _ = Safe(async () => {
                    await ManageSemesters();
                    if (!closed && page == PageKind.Semesters) ShowSemesterEditor(null);
                })));
            foreach (var name in semesters.Items.OfType<string>())
            {
                var item = new ToggleMenuFlyoutItem { Text = name, IsChecked = name == semester,
                    IsEnabled = !busy && !semesterReordering };
                item.Click += (_, _) => { if (!busy && !semesterReordering) semesters.SelectedItem = name; };
                semesterMenu.Items.Add(item);
            }
        };
        semesterPicker.Flyout = semesterMenu;
        NavigationItemView Link(PageKind target, string name, string glyph, Action action)
        {
            var view = new NavigationItemView(target.ToString(), name, glyph, null, action, motion, true, true);
            compactNavigation.Add((target, view));
            return view;
        }
        var overviewLink = Link(PageKind.Browser, "课程概览", "\uE80F", () => _ = Safe(() => Navigate(null)));
        var create = Ui.IconButton("新建课程", "\uE710", () => _ = Safe(CreateCourse));
        expand.Width = semesterPicker.Width = create.Width = 40;
        var top = Ui.Stack(expand, semesterPicker, overviewLink, create); top.Spacing = 8;
        sidebarRail.Children.Add(top);
        var bottom = Ui.Stack(
            Link(PageKind.Semesters, "学期管理", "\uE787", () => _ = Safe(ManageSemesters)),
            Link(PageKind.Trash, "回收站", "\uE74D", () => _ = Safe(ShowTrash)),
            Link(PageKind.Settings, "设置", "\uE713", () => _ = Safe(ShowSettings)));
        bottom.Spacing = 4; Grid.SetRow(bottom, 2); sidebarRail.Children.Add(bottom);
    }

    void UpdateNavigationSelection()
    {
        bool atOverview = page == PageKind.Browser && current == null && !IsSearching;
        overviewNav.Select(atOverview);
        semesterNav.Select(page == PageKind.Semesters);
        trashNav.Select(page == PageKind.Trash);
        settingsNav.Select(page == PageKind.Settings);
        foreach (var item in compactNavigation)
            item.View.Select(item.Page == PageKind.Browser ? atOverview : page == item.Page);
    }
}
