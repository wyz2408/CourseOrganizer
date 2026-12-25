using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    enum PageKind { Browser, Semesters, Trash, Settings }
    PageKind page;
    readonly ListView semesterList = new() { SelectionMode = ListViewSelectionMode.Single };
    readonly ListView trashList = new() { SelectionMode = ListViewSelectionMode.Extended };
    readonly TextBox semesterName = new() { Header = "学期名称" };
    readonly StackPanel semesterEditor = new() { Visibility = Visibility.Collapsed, Spacing = 12 };
    readonly TextBlock semesterError = Ui.Text("");
    string? editingSemester;
    long managementVersion;
    readonly Grid managementPages = new();
    FrameworkElement? semesterPage, trashPage, settingsPage;
    readonly TextBlock noSemesters = Ui.Text("暂无学期", 18), noTrash = Ui.Text("回收站为空", 20);
    Button? clearTrashButton;

    void ShowManagementPage(FrameworkElement view)
    {
        if (!ReferenceEquals(managementHost.Content, managementPages)) managementHost.Content = managementPages;
        foreach (var child in managementPages.Children)
            child.Visibility = ReferenceEquals(child, view) ? Visibility.Visible : Visibility.Collapsed;
    }

    void EnsureSemesterPage()
    {
        if (semesterPage != null) return;
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        commands.Children.Add(ManagementButton("新建学期", "\uE710", () => { ShowSemesterEditor(null); return Task.CompletedTask; }));
        semesterList.ItemTemplate = Ui.DataTemplate("SemesterRowTemplate");
        semesterList.ItemContainerStyle = Ui.Style("SemesterRowStyle");
        semesterList.ItemsSource = semesterRows;
        semesterList.RightTapped += SemesterContext;
        semesterList.KeyDown += (_, e) => {
            if (busy || semesterReordering || semesterEditor.Visibility == Visibility.Visible ||
                semesterList.SelectedItem is not SemesterRow row) return;
            if (e.Key == Windows.System.VirtualKey.F2) { e.Handled = true; ShowSemesterEditor(row); }
            else if (e.Key == Windows.System.VirtualKey.Delete) { e.Handled = true; _ = Safe(() => DeletePaths([row.Path])); }
        };
        semesterList.ContainerContentChanging += (_, e) => {
            if (e.InRecycleQueue) return;
            Ui.AttachPressFeedback(e.ItemContainer); Ui.RoundItem(e.ItemContainer);
            if (e.Phase == 0) e.RegisterUpdateCallback((_, next) => { if (!next.InRecycleQueue) Ui.RoundItem(next.ItemContainer); });
        };
        semesterEditor.Children.Add(semesterName); semesterEditor.Children.Add(semesterError);
        var editActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        editActions.Children.Add(ManagementButton("保存", "\uE74E", SaveSemester));
        void CancelSemesterEdit()
        {
            semesterEditor.Visibility = Visibility.Collapsed;
            if (refreshDeferred) { refreshDeferred = false; _ = Safe(Refresh); }
        }
        editActions.Children.Add(Ui.Button("取消", CancelSemesterEdit));
        semesterEditor.Children.Add(editActions);
        bool composing = false;
        semesterName.TextCompositionStarted += (_, _) => composing = true;
        semesterName.TextCompositionEnded += (_, _) => composing = false;
        semesterName.Unloaded += (_, _) => composing = false;
        semesterName.KeyDown += (_, e) => {
            if (composing) return;
            if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; CancelSemesterEdit(); return; }
            if (e.Key != Windows.System.VirtualKey.Enter || busy) return;
            e.Handled = true; _ = Safe(SaveSemester);
        };
        var content = new Grid { RowSpacing = 12 };
        content.RowDefinitions.Add(new() { Height = GridLength.Auto });
        content.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(semesterEditor);
        var listHost = new Grid();
        // The entire padded list is one insertion surface, including space above the first row.
        semesterList.Padding = new Thickness(0, 12, 0, 12);
        listHost.Children.Add(semesterList);
        semesterLanding.BorderBrush = Ui.Resource("AccentFillColorDefaultBrush");
        listHost.Children.Add(semesterLanding);
        Grid.SetRow(listHost, 1); content.Children.Add(listHost);
        noSemesters.HorizontalAlignment = HorizontalAlignment.Center; noSemesters.VerticalAlignment = VerticalAlignment.Center;
        noSemesters.IsHitTestVisible = false; Grid.SetRow(noSemesters, 1); content.Children.Add(noSemesters);
        semesterPage = ManagementPanel(commands, content);
        managementPages.Children.Add(semesterPage);
    }

    void EnsureTrashPage()
    {
        if (trashPage != null) return;
        trashList.ItemTemplate = Ui.DataTemplate("TrashRowTemplate"); trashList.ItemContainerStyle = Ui.Style("FileRowStyle");
        var header = new Grid { ColumnSpacing = 16, Padding = new Thickness(60, 8, 8, 8) };
        header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); header.ColumnDefinitions.Add(new() { Width = new GridLength(140) });
        header.Children.Add(Ui.Text("名称 / 原位置", 12)); var dateLabel = Ui.Text("删除时间", 12);
        Grid.SetColumn(dateLabel, 1); header.Children.Add(dateLabel); trashList.Header = header;
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var restore = ManagementButton("恢复", "\uE777", () => RestoreTrash(false));
        var keepBoth = ManagementButton("恢复并保留两份", "\uE8C8", () => RestoreTrash(true));
        var purge = ManagementButton("永久删除", "\uE74D", () => PurgeTrash(false));
        clearTrashButton = ManagementButton("清空回收站", "\uE894", () => PurgeTrash(true));
        commands.Children.Add(restore); commands.Children.Add(keepBoth); commands.Children.Add(purge); commands.Children.Add(clearTrashButton);
        void Selection() => restore.IsEnabled = keepBoth.IsEnabled = purge.IsEnabled = trashList.SelectedItems.Count > 0;
        trashList.SelectionChanged += (_, _) => Selection(); Selection();
        var content = new Grid(); content.Children.Add(trashList);
        noTrash.HorizontalAlignment = HorizontalAlignment.Center; noTrash.VerticalAlignment = VerticalAlignment.Center;
        noTrash.IsHitTestVisible = false; content.Children.Add(noTrash);
        trashPage = ManagementPanel(commands, content); managementPages.Children.Add(trashPage);
    }
    [Microsoft.UI.Xaml.Data.Bindable]
    public sealed class SemesterRow
    {
        public string Name { get; }
        public string Path { get; }
        public int CourseCount { get; }
        public string Summary => $"{CourseCount} 门课程";

        public SemesterRow(string name, string path, int courseCount)
        {
            Name = name;
            Path = path;
            CourseCount = courseCount;
        }
    }
    [Microsoft.UI.Xaml.Data.Bindable]
    public sealed class TrashRow
    {
        public TrashItem Item { get; }
        public string Location { get; }
        public string Name => Item.Name;
        public string Time => Item.DeletedAt.ToString("yyyy-MM-dd HH:mm");

        public TrashRow(TrashItem item, string location)
        {
            Item = item;
            Location = location;
        }
    }
    async Task OpenManagement(PageKind target)
    {
        if (busy) return;
        if (target == page && managementHost.Visibility == Visibility.Visible && managementHost.IsEnabled)
        {
            if (semesterEditor.Visibility != Visibility.Visible) await RefreshManagement(false);
            return;
        }
        CancelInlineEdit(); BeginNavigation(); ResetSearchForNavigation();
        page = target; viewReady = false; semesterEditor.Visibility = Visibility.Collapsed;
        var ticket = navigationVersion;
        UpdateNavigationSelection();
        SelectCourseNavigation();
        browserChrome.Visibility = overview.Visibility = files.Visibility = emptyState.Visibility = Visibility.Collapsed;
        heroIcon.Visibility = managementHost.Visibility = Visibility.Collapsed;
        title.Text = target == PageKind.Semesters ? "学期管理" : target == PageKind.Trash ? "回收站" : "设置";
        status.Text = "";
        await RefreshManagement(reloadSidebar: refreshDeferred);
        if (!closed && ticket == navigationVersion && page == target) motion.Entrance(managementHost, 8);
    }
    Task ManageSemesters() => OpenManagement(PageKind.Semesters);
    Task ShowTrash() => OpenManagement(PageKind.Trash);
    Task ShowSettings() => OpenManagement(PageKind.Settings);
    Grid ManagementPanel(FrameworkElement commands, FrameworkElement content)
    {
        var panel = new Grid { RowSpacing = 16, Padding = new Thickness(12, 0, 12, 16) };
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto }); panel.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        if (commands is StackPanel group)
        {
            commands = new ScrollViewer { Content = group, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }
        panel.Children.Add(commands); Grid.SetRow(content, 1); panel.Children.Add(content); return panel;
    }
    Button ManagementButton(string label, string glyph, Func<Task> action)
    {
        var b = Ui.Button(label, () => _ = Safe(action));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 }); row.Children.Add(Ui.Text(label));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
        b.Content = row; b.CornerRadius = new CornerRadius(6); b.Padding = new Thickness(12, 8, 12, 8); return b;
    }
    async Task RefreshManagement(bool reloadSidebar = true)
    {
        if (semesterReordering) { refreshDeferred = true; return; }
        var ticket = ++managementVersion;
        if (reloadSidebar)
        {
            refreshDeferred = false;
            var activeRoot = semester == null ? null : Path.Combine(ws.Courses, semester);
            var coursePaths = activeRoot == null ? Array.Empty<string>() : await Task.Run(() => ws.Directories(activeRoot));
            if (ticket != managementVersion || closed) return;
            var folderMap = await Task.Run(() => coursePaths.ToDictionary(p => p, p => ws.Directories(p)));
            if (ticket != managementVersion || closed || page == PageKind.Browser) return;
            SyncCourseNavigation(coursePaths, folderMap);
            SyncCourseCards(coursePaths);
            sidebarSemester = semester;
        }
        browserChrome.Visibility = Visibility.Collapsed; overview.Visibility = files.Visibility = emptyState.Visibility = Visibility.Collapsed;
        heroIcon.Visibility = Visibility.Collapsed;
        UpdateNavigationSelection();
        if (page == PageKind.Semesters)
        {
            title.Text = "学期管理";
            var rows = await Task.Run(() => ws.Semesters().Select(p => new SemesterRow(Path.GetFileName(p), p, ws.Directories(p).Length)).ToArray());
            if (closed || ticket != managementVersion || page != PageKind.Semesters) return;
            var selected = (semesterList.SelectedItem as SemesterRow)?.Name ?? semester;
            try { EnsureSemesterPage(); }
            catch (Exception ex) { throw new InvalidOperationException("创建学期管理界面失败。", ex); }
            // Preserve containers and native drag animations when data is unchanged.
            bool changed = rows.Length != semesterRows.Count || rows.Where((row, i) =>
                i >= semesterRows.Count || row.Name != semesterRows[i].Name || row.CourseCount != semesterRows[i].CourseCount).Any();
            if (changed)
            {
                semesterRows.Clear();
                foreach (var row in rows) semesterRows.Add(row);
            }
            semesterList.SelectedItem = semesterRows.FirstOrDefault(x => x.Name == selected);
            noSemesters.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowManagementPage(semesterPage!);
            status.Text = $"{rows.Length} 个学期";
        }
        else if (page == PageKind.Trash)
        {
            title.Text = "回收站";
            var items = await Task.Run(engine.ListTrash);
            if (closed || ticket != managementVersion || page != PageKind.Trash) return;
            try { EnsureTrashPage(); }
            catch (Exception ex) { throw new InvalidOperationException("创建回收站界面失败。", ex); }
            if (trashList.ItemsSource is not TrashRow[] oldRows ||
                !oldRows.Select(x => x.Item.Id).SequenceEqual(items.Select(x => x.Id)))
                trashList.ItemsSource = items.Select(x => new TrashRow(x, TrashLocation(x))).ToArray();
            clearTrashButton!.IsEnabled = items.Count > 0;
            noTrash.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowManagementPage(trashPage!); status.Text = $"{items.Count} 个已删除项目";
        }
        else
        {
            title.Text = "设置";
            if (settingsPage == null) { settingsPage = BuildSettingsPage(); managementPages.Children.Add(settingsPage); }
            ShowManagementPage(settingsPage); status.Text = "";
        }
        managementHost.Visibility = Visibility.Visible;
        UpdateCommands();
    }
    void ShowSemesterEditor(SemesterRow? row)
    { editingSemester = row?.Path; semesterName.Text = row?.Name ?? ""; semesterError.Text = ""; semesterEditor.Visibility = Visibility.Visible; semesterName.Focus(FocusState.Programmatic); semesterName.SelectAll(); }
    void SemesterContext(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        if (busy || semesterReordering || semesterEditor.Visibility == Visibility.Visible) return;
        var element = e.OriginalSource as DependencyObject;
        while (element != null && element != semesterList)
        {
            if (element is FrameworkElement { DataContext: SemesterRow row })
            {
                semesterList.SelectedItem = row;
                var menu = new MenuFlyout();
                menu.Items.Add(Ui.Menu("重命名", () => ShowSemesterEditor(row)));
                menu.Items.Add(Ui.Menu("删除", () => _ = Safe(() => DeletePaths([row.Path]))));
                menu.ShowAt(semesterList, e.GetPosition(semesterList));
                e.Handled = true; return;
            }
            element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element);
        }
    }
    async Task SaveSemester()
    {
        string name;
        try { name = PathGuard.Name(semesterName.Text); }
        catch (Exception ex) { semesterError.Text = ex.Message; return; }
        string? old = editingSemester; bool wasCurrent = old != null && semester == Path.GetFileName(old); var next = Path.Combine(ws.Courses, name);
        if (PathGuard.Exists(next) && !string.Equals(old, next, StringComparison.OrdinalIgnoreCase)) { semesterError.Text = "已存在同名学期。"; return; }
        semesterEditor.Visibility = Visibility.Collapsed;
        await Mutate(async () => {
            if (old == null) { await engine.CreateFolder(ws.Courses, name); ws.Settings.Order.Add(name); }
            else if (Path.GetFileName(old) != name) await engine.Rename(old, name);
            ws.Save();
        });
        // Mutate already refreshed the page; only reconcile again when the active semester was renamed.
        if (wasCurrent) { semester = name; current = course = null; await RefreshSemesters(name); await Refresh(); }
        semesterList.SelectedItem = (semesterList.ItemsSource as IEnumerable<SemesterRow>)?.FirstOrDefault(x => x.Name == name);
    }
    string TrashLocation(TrashItem item)
    {
        string p = item.RelativeLocation ?? Path.GetRelativePath(ws.Courses, item.OriginalPath);
        return Path.IsPathRooted(p) || p == ".." || p.StartsWith(".." + Path.DirectorySeparatorChar) ? "原位置不可用" : p.Replace('/', '\\');
    }
    async Task RestoreTrash(bool keepBoth)
    {
        var selected = trashList.SelectedItems.Cast<TrashRow>().Select(x => x.Item).ToArray();
        if (selected.Length == 0) return;
        await Mutate(async () => { foreach (var item in selected) await engine.Restore(item, keepBoth); });
    }
    async Task PurgeTrash(bool all)
    {
        var selected = all ? (await Task.Run(engine.ListTrash)).ToArray() : trashList.SelectedItems.Cast<TrashRow>().Select(x => x.Item).ToArray();
        if (selected.Length == 0 || !await Confirm("永久删除", $"永久删除 {selected.Length} 个项目及内部资料？此操作无法撤销。")) return;
        await Mutate(async () => { foreach (var item in selected) await engine.Purge(item); });
    }
}
