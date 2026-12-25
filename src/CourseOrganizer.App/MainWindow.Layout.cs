using CourseOrganizer.App.Services;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly Grid sidebarRail = new() { Width = 56, Visibility = Visibility.Collapsed };
    readonly Grid browserChrome = new();
    readonly Grid operationHost = new() { Visibility = Visibility.Collapsed };
    readonly Border fileDropOutline = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly ProgressBar loadIndicator = new() { IsIndeterminate = true, Height = 2,
        VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly ContentControl managementHost = new() { Visibility = Visibility.Collapsed,
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly TextBlock emptyTitle = Ui.Text("暂无课程", 20);
    Button emptyAction = null!, sortButton = null!;
    readonly StackPanel fileTools = new() { Orientation = Orientation.Horizontal, Spacing = 5 };
    readonly FontIcon emptyGlyph = new() { FontSize = 36, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Border filterMarker = new() { Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 5, 5, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    Button backButton = null!, forwardButton = null!, refreshButton = null!, searchFilterButton = null!;
    Button undoButton = null!, newFolderButton = null!, copyButton = null!, cutButton = null!, pasteButton = null!, renameButton = null!, deleteButton = null!;
    NavigationItemView semesterNav = null!, trashNav = null!, overviewNav = null!, settingsNav = null!;
    readonly List<(PageKind Page, NavigationItemView View)> compactNavigation = new();
    void BuildUi()
    {
        startupStage = "构建主窗口";
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(fusedTitleBar);
        ExtendsContentIntoTitleBar = true; SetTitleBar(fusedTitleBar);
        Grid.SetRow(layout, 1); root.Children.Add(layout);
        layout.ColumnDefinitions.Add(sidebarColumn);
        layout.ColumnDefinitions.Add(new() { Width = new GridLength(8) });
        layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        sidebarHost.HorizontalAlignment = HorizontalAlignment.Left;
        sidebarHost.SizeChanged += (_, _) => sidebarHost.Clip = new RectangleGeometry {
            Rect = new Rect(0, 0, Math.Max(0, sidebarHost.ActualWidth), Math.Max(0, sidebarHost.ActualHeight)) };
        sidebarHost.Children.Add(sidebar); sidebarHost.Children.Add(sidebarRail); layout.Children.Add(sidebarHost);
        sidebar.Padding = new Thickness(12, 8, 8, 12);
        ConfigureSemesterReorder();
        semesterError.Foreground = Ui.Resource("SystemFillColorCriticalBrush");
        sidebar.RowDefinitions.Add(new() { Height = GridLength.Auto });
        sidebar.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        sidebar.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var selector = new Grid { ColumnSpacing = 8 };
        selector.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        selector.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        semesters.MinWidth = 0; semesters.PlaceholderText = "选择学期"; AutomationProperties.SetName(semesters, "学期");
        selector.Children.Add(semesters);
        var collapse = Ui.IconButton("收起边栏", "\uE76B", ToggleSidebar); collapse.Content = Ui.SidebarIcon(false);
        Grid.SetColumn(collapse, 1); selector.Children.Add(collapse);
        semesters.SelectionChanged += async (_, _) => {
            if (loading || busy || semesterReordering) return;
            CancelInlineEdit(); var ticket = BeginNavigation(); page = PageKind.Browser;
            semester = semesters.SelectedItem as string; ws.Settings.Semester = semester;
            current = course = null; ResetSearchForNavigation(); nav.Reset();
            await Safe(async () => {
                await Refresh();
                if (ticket != navigationVersion || closed || busy) return;
                motion.Entrance(body, 5, MotionService.SemesterDuration);
                ws.Save();
            });
        };
        var section = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        section.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); section.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var caption = Ui.Text("课程"); caption.Style = Ui.Style("SecondaryTextStyle"); caption.VerticalAlignment = VerticalAlignment.Center; caption.Margin = new Thickness(12, 0, 0, 0);
        section.Children.Add(caption); var create = Ui.IconButton("新建课程", "\uE710", () => _ = Safe(CreateCourse));
        Grid.SetColumn(create, 1); section.Children.Add(create);
        overviewNav = new("overview", "课程概览", "\uE80F", null, () => _ = Safe(() => Navigate(null)), motion, true);
        sidebar.Children.Add(Ui.Stack(selector, overviewNav, section));
        courseNav.ItemContainerStyle = Ui.Style("NavigationListItemStyle");
        ScrollViewer.SetHorizontalScrollBarVisibility(courseNav, ScrollBarVisibility.Disabled);
        Grid.SetRow(courseNav, 1); sidebar.Children.Add(courseNav);
        semesterNav = new("semesters", "学期管理", "\uE787", null, () => _ = Safe(ManageSemesters), motion, true);
        trashNav = new("trash", "回收站", "\uE74D", null, () => _ = Safe(ShowTrash), motion, true);
        settingsNav = new NavigationItemView("settings", "设置", "\uE713", null, () => _ = Safe(ShowSettings), motion, true);
        var footer = Ui.Stack(semesterNav, trashNav, settingsNav); footer.Spacing = 4; Grid.SetRow(footer, 2); sidebar.Children.Add(footer);
        BuildCompactSidebar();
        var splitter = new Thumb { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(splitter, "调整侧栏宽度");
        ToolTipService.SetToolTip(splitter, "拖动调整边栏宽度，双击还原");
        splitter.DoubleTapped += (_, e) => {
            if (!sidebarOpen || busy || semesterReordering) return;
            e.Handled = true;
            ws.Settings.Sidebar = 260;
            ApplySidebar(false);
        };
        splitter.DragDelta += (_, e) => {
            if (!sidebarOpen || busy || semesterReordering) return;
            motion.Stop(sidebarHost);
            ws.Settings.Sidebar = Math.Clamp(sidebarHost.ActualWidth + e.HorizontalChange, 220, SidebarLimit);
            sidebar.Width = sidebarHost.Width = ws.Settings.Sidebar;
        };
        Grid.SetColumn(splitter, 1); layout.Children.Add(splitter);
        var surface = new Border { Style = Ui.Style("ContentSurfaceStyle"), Margin = new Thickness(0, 0, 8, 8), Child = main };
        Grid.SetColumn(surface, 2); layout.Children.Add(surface);
        main.Padding = new Thickness(16, 8, 16, 8);
        main.RowDefinitions.Add(new() { Height = GridLength.Auto }); main.RowDefinitions.Add(new() { Height = GridLength.Auto });
        main.RowDefinitions.Add(new() { Height = GridLength.Auto });
        main.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); main.RowDefinitions.Add(new() { Height = GridLength.Auto });
        browserChrome.Children.Add(BuildToolbar()); main.Children.Add(browserChrome);
        pageHeader.Margin = new Thickness(8, 12, 8, 16);
        pageHeader.HorizontalAlignment = HorizontalAlignment.Stretch;
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        title.Style = Ui.Style("CourseHeaderStyle"); title.TextWrapping = TextWrapping.NoWrap; title.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(heroIcon); heading.Children.Add(title); pageHeader.Children.Add(heading);
        pageHeader.SizeChanged += (_, e) => title.MaxWidth = Math.Max(80, e.NewSize.Width - 64);
        Grid.SetRow(pageHeader, 1); main.Children.Add(pageHeader);
        Grid.SetRow(body, 3); main.Children.Add(body);
        body.Children.Add(overview); body.Children.Add(files); body.Children.Add(emptyState); body.Children.Add(managementHost);
        fileDropOutline.Style = Ui.Style("DropIndicatorStyle"); body.Children.Add(fileDropOutline);
        body.Children.Add(loadIndicator);
        loadingDelay.Tick += (_, _) => {
            loadingDelay.Stop();
            if (!closed && page == PageKind.Browser && loadCts is { IsCancellationRequested: false })
                loadIndicator.Visibility = Visibility.Visible;
        };
        operationHost.HorizontalAlignment = HorizontalAlignment.Right;
        operationHost.VerticalAlignment = VerticalAlignment.Bottom;
        operationHost.Margin = new Thickness(16); operationHost.Width = 360;
        Grid.SetRow(operationHost, 1); root.Children.Add(operationHost);
        operationDelay.Tick += (_, _) => {
            operationDelay.Stop();
            if (!busy || closed || activeProgress == null) return;
            operationHost.Visibility = Visibility.Visible;
            motion.Entrance(operationHost, 5, 135);
        };
        progressTimer.Tick += (_, _) => RenderProgress();
        emptyGlyph.IsHitTestVisible = emptyTitle.IsHitTestVisible = false;
        emptyState.Children.Add(emptyGlyph);
        emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        emptyTitle.TextAlignment = TextAlignment.Center;
        emptyState.Children.Add(emptyTitle);
        emptyAction = Ui.Button("新建课程", () => _ = Safe(EmptyAction));
        emptyAction.HorizontalAlignment = HorizontalAlignment.Center;
        emptyState.Children.Add(emptyAction);
        emptyAction.AllowDrop = true;
        emptyAction.DragOver += (_, e) => FileDragOver(files, e);
        emptyAction.Drop += FileDrop;
        emptyAction.DragLeave += (_, _) => HighlightFileDrop(null);
        files.ItemTemplate = Ui.DataTemplate("FileDetailsTemplate");
        files.ItemContainerStyle = Ui.Style("FileRowStyle");
        ConfigureDetails();
        files.ContainerContentChanging += FileContainerChanged;
        overview.ItemTemplate = Ui.DataTemplate("CourseCardTemplate"); overview.ItemContainerStyle = Ui.Style("CourseCardContainerStyle");
        overview.Padding = new Thickness(4); overview.ItemsSource = courseCards;
        overview.ContainerContentChanging += (_, e) => {
            if (!e.InRecycleQueue) {
                AttachCardMotion(e.ItemContainer);
            }
        };
        overview.ItemClick += (_, e) => { if (viewReady && page == PageKind.Browser && e.ClickedItem is CourseCard c) _ = Safe(() => Navigate(c.Path)); };
        overview.RightTapped += OverviewContext;
        files.DoubleTapped += (_, e) => {
            if (editingPath != null || loadCts != null || !viewReady) return;
            for (var node = e.OriginalSource as DependencyObject; node != null && node != files;
                 node = VisualTreeHelper.GetParent(node))
            {
                if (node is not ListViewItem { Content: CourseOrganizer.Core.Entry clicked }) continue;
                e.Handled = true;
                _ = Safe(() => OpenEntry(clicked));
                break;
            }
        };
        files.SelectionChanged += (_, _) => { if (page == PageKind.Browser && viewReady && loadCts == null) { UpdateStatus(); UpdateCommands(); } };
        files.RightTapped += FileContext; files.DragLeave += (_, _) => HighlightFileDrop(null); files.DragItemsStarting += DragStart;
        files.DragItemsCompleted += (_, _) => { EndDragFeedback(); ResumeWorkspaceRefresh(); }; files.DragOver += FileDragOver; files.Drop += FileDrop;
        root.DragLeave += (_, _) => ClearDropHighlights();
        root.PointerCanceled += (_, _) => ClearDropHighlights();
        crumbs.ItemClicked += (sender, e) => { if (e.Index < crumbPaths.Count) _ = Safe(() => Navigate(crumbPaths[e.Index])); };
        search.TextCompositionStarted += (_, _) => composingSearch = true;
        search.TextCompositionEnded += (_, _) => { composingSearch = false; ScheduleSearch(); };
        search.TextChanged += (_, _) => { if (search.Text != observedQuery) ScheduleSearch(); };
        search.KeyDown += (_, e) => {
            if (composingSearch) return;
            if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; ScheduleSearch(true); }
            else if (e.Key == Windows.System.VirtualKey.Escape && (IsSearching || HasFilters))
            {
                e.Handled = true;
                ResetSearchForNavigation();
                ScheduleSearch(true);
            }
        };
        status.Style = Ui.Style("SecondaryTextStyle"); status.Margin = new Thickness(8, 6, 0, 0);
        Grid.SetRow(status, 4); main.Children.Add(status);
        root.KeyDown += KeyDown;
        startupStage = "初始化主题与标题栏颜色"; appearance = new AppearanceService(this, root);
    }
    UIElement BuildToolbar()
    {
        var chrome = new StackPanel { Spacing = 8 };
        var addressRow = new Grid { ColumnSpacing = 6 };
        addressRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); addressRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); addressRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var navButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        backButton = Ui.IconButton("后退", "\uE72B", () => _ = Safe(async () => { if (nav.CanBack) await Navigate(nav.Back(), false); }));
        forwardButton = Ui.IconButton("前进", "\uE72A", () => _ = Safe(async () => { if (nav.CanForward) await Navigate(nav.Forward(), false); }));
        refreshButton = Ui.IconButton("刷新  F5", "\uE72C", () => _ = Safe(Refresh));
        navButtons.Children.Add(backButton); navButtons.Children.Add(forwardButton); navButtons.Children.Add(refreshButton); addressRow.Children.Add(navButtons);
        crumbs.MinWidth = 0; crumbs.MaxWidth = double.PositiveInfinity; crumbs.VerticalAlignment = VerticalAlignment.Center;
        var address = new Border { Style = Ui.Style("ContentSurfaceStyle"), Padding = new Thickness(8, 0, 8, 0), Child = crumbs, MinWidth = 80 };
        Grid.SetColumn(address, 1); addressRow.Children.Add(address);
        search.VerticalAlignment = VerticalAlignment.Center;
        ToolTipService.SetToolTip(search, "搜索  Ctrl+F · 清除  Esc");
        search.PlaceholderText = "搜索课程、老师、文件";
        AutomationProperties.SetName(search, "搜索课程、老师、文件");
        var searchGroup = new Grid { ColumnSpacing = 4 };
        searchGroup.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        searchGroup.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        searchFilterButton = Ui.IconButton("搜索筛选", "\uE71C", () => { });
        searchFilterButton.Flyout = BuildSearchFilter();
        filterMarker.Background = Ui.Resource("AccentFillColorDefaultBrush");
        searchGroup.Children.Add(search);
        Grid.SetColumn(searchFilterButton, 1); searchGroup.Children.Add(searchFilterButton);
        Grid.SetColumn(filterMarker, 1); searchGroup.Children.Add(filterMarker);
        Grid.SetColumn(searchGroup, 2); addressRow.Children.Add(searchGroup);
        addressRow.RowDefinitions.Add(new() { Height = GridLength.Auto });
        addressRow.RowDefinitions.Add(new() { Height = GridLength.Auto });
        chrome.Children.Add(addressRow);
        bool wrapped = false;
        chrome.SizeChanged += (_, e) => {
            double width = e.NewSize.Width;
            bool wrap = width < (wrapped ? 580 : 556);
            if (wrap != wrapped)
            {
                wrapped = wrap;
                Grid.SetColumn(searchGroup, wrap ? 0 : 2);
                Grid.SetColumnSpan(searchGroup, wrap ? 3 : 1);
                Grid.SetRow(searchGroup, wrap ? 1 : 0);
                addressRow.RowSpacing = wrap ? 6 : 0;
            }
            searchGroup.Width = wrap ? double.NaN : Math.Clamp(width * .36, 224, 360);
        };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        toolbar.Children.Add(fileTools);
        Button Add(string label, string glyph, Func<Task> action, StackPanel? group = null)
        {
            var button = Ui.IconButton(label, glyph, () => _ = Safe(action));
            (group ?? fileTools).Children.Add(button);
            return button;
        }
        newFolderButton = Add("新建文件夹  Ctrl+Shift+N", "\uE8F4", NewFolder);
        fileTools.Children.Add(new Border { Width = 1, Height = 22, Margin = new Thickness(5, 0, 5, 0), Background = Ui.Resource("DividerStrokeColorDefaultBrush") });
        cutButton = Add("剪切  Ctrl+X", "\uE8C6", () => { CopySelection(true); return Task.CompletedTask; });
        copyButton = Add("复制  Ctrl+C", "\uE8C8", () => { CopySelection(false); return Task.CompletedTask; });
        pasteButton = Add("粘贴  Ctrl+V", "\uE77F", Paste);
        renameButton = Add("重命名  F2", "\uE8AC", RenameSelected);
        deleteButton = Add("删除  Delete", "\uE74D", () => DeletePaths(Selected().Select(x => x.FullPath).ToArray()));
        sortButton = Add("排序", "\uE8CB", () => Task.CompletedTask);
        var sortMenu = new MenuFlyout(); FillSortMenu(sortMenu.Items); sortButton.Flyout = sortMenu;
        sortMenu.Opening += (_, _) => { sortMenu.Items.Clear(); FillSortMenu(sortMenu.Items); };
        undoButton = Add("撤销  Ctrl+Z", "\uE7A7", UndoWithFeedback, toolbar);
        chrome.Children.Add(new ScrollViewer { Content = toolbar, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var operation = new StackPanel { Spacing = 10 };
        var operationHeader = new Grid();
        operationHeader.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        operationHeader.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        operationTitle.VerticalAlignment = VerticalAlignment.Center;
        operationHeader.Children.Add(operationTitle); Grid.SetColumn(cancel, 1); operationHeader.Children.Add(cancel);
        operation.Children.Add(operationHeader);
        progress.Visibility = Visibility.Collapsed; operation.Children.Add(progress);
        progressText.TextWrapping = TextWrapping.NoWrap; progressText.TextTrimming = TextTrimming.CharacterEllipsis;
        operationCount.Style = Ui.Style("SecondaryTextStyle");
        operation.Children.Add(progressText); operation.Children.Add(operationCount);
        operationHost.Children.Add(new Border { Style = Ui.Style("ContentSurfaceStyle"), Padding = new Thickness(20), Child = operation });
        return chrome;
    }
    void UpdateCommands()
    {
        if (undoButton == null) return;
        undoButton.IsEnabled = !busy && editingPath == null && engine.UndoCount > 0;
        search.IsEnabled = !busy;
        sidebarHost.IsHitTestVisible = !busy;
        crumbs.IsEnabled = !busy;
        overview.IsEnabled = !busy;
        files.CanDragItems = !busy && editingPath == null;
        detailHeader.IsHitTestVisible = !busy && editingPath == null && loadCts == null;
        managementHost.IsEnabled = !busy;
        var browsing = page == PageKind.Browser;
        bool showFiles = browsing && (current != null || IsSearching);
        bool ready = showFiles && !busy && loadCts == null && viewReady && editingPath == null;
        var inFolder = ready && current != null && !IsSearching;
        int n = ready ? files.SelectedItems.Count : 0;
        fileTools.Visibility = showFiles ? Visibility.Visible : Visibility.Collapsed;
        undoButton.Visibility = showFiles || engine.UndoCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        sortButton.IsEnabled = ready && entries.Count > 0;
        filterMarker.Visibility = HasFilters
            ? Visibility.Visible : Visibility.Collapsed;
        UpdateEmptyState();
        newFolderButton.IsEnabled = inFolder;
        pasteButton.IsEnabled = inFolder && clipboard.Length > 0;
        deleteButton.IsEnabled = n > 0;
        copyButton.IsEnabled = cutButton.IsEnabled = n > 0 &&
            (!IsSearching || !files.SelectedItems.OfType<CourseOrganizer.Core.Entry>().Any(x => x.IsCourse));
        renameButton.IsEnabled = !busy && n == 1 && page == PageKind.Browser;
        backButton.IsEnabled = !busy && nav.CanBack; forwardButton.IsEnabled = !busy && nav.CanForward; refreshButton.IsEnabled = searchFilterButton.IsEnabled = !busy;
    }
    void FillSortMenu(IList<MenuFlyoutItemBase> items)
    {
        foreach (var key in detailNames)
        {
            var item = new ToggleMenuFlyoutItem { Text = key, IsChecked = sort == key };
            item.Click += (_, _) => ChangeSort(key, descending);
            items.Add(item);
        }
        items.Add(new MenuFlyoutSeparator());
        foreach (bool reverse in new[] { false, true })
        {
            var item = new ToggleMenuFlyoutItem { Text = reverse ? "降序" : "升序", IsChecked = reverse == descending };
            item.Click += (_, _) => ChangeSort(sort, reverse);
            items.Add(item);
        }
    }
}
