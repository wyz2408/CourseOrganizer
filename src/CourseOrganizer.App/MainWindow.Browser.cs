using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using CourseOrganizer.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;
using Windows.Storage;
using Windows.System;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    async Task RefreshSemesters(string? selected)
    {
        var request = ++semesterRefreshVersion;
        var names = await Task.Run(() => ws.Semesters().Select(Path.GetFileName).ToArray());
        if (request != semesterRefreshVersion || closed)
            return;
        loading = true;
        semesters.ItemsSource = names;
        semester = names.Contains(selected) ? selected : names.FirstOrDefault();
        semesters.SelectedItem = semester;
        loading = false;
        if (current != null && !Directory.Exists(current))
        {
            current = course = null;
            nav.Reset();
        }
    }

    readonly DispatcherTimer loadingDelay = new() { Interval = TimeSpan.FromMilliseconds(200) };
    bool composingSearch, refreshingSidebar, viewReady;
    Task Refresh() => RefreshView(reloadSidebar: true);

    // Use one owner for browsing, search and debounce. A superseded request cannot
    // re-enable the previous selection or turn off another request's progress bar.
    async Task RefreshView(bool reloadSidebar, bool debounce = false)
    {
        if (ws == null || closed || editingPath != null) return;
        if (page != PageKind.Browser) { await RefreshManagement(); return; }
        browserChrome.Visibility = Visibility.Visible;
        managementHost.Visibility = Visibility.Collapsed;
        loadCts?.Cancel();
        using var request = new CancellationTokenSource();
        loadCts = request;
        var ct = request.Token;
        var version = ++refreshVersion;
        refreshingSidebar |= reloadSidebar;
        files.IsHitTestVisible = false;
        viewReady = false;
        emptyState.Visibility = Visibility.Collapsed;
        loadingDelay.Stop();
        UpdateNavigationSelection();
        UpdateCommands();
        try
        {
            if (debounce) await Task.Delay(250, ct);
            ct.ThrowIfCancellationRequested();
            loadingDelay.Start();
            if (refreshingSidebar)
            {
                var semesterRoot = semester == null ? null : Path.Combine(ws.Courses, semester);
                var courses = semesterRoot == null ? Array.Empty<string>() :
                    await Task.Run(() => ws.Directories(semesterRoot, ct), ct);
                var folders = await Task.Run(() => courses.ToDictionary(p => p, p => ws.Directories(p, ct)), ct);
                ct.ThrowIfCancellationRequested();
                if (version != refreshVersion || closed || page != PageKind.Browser) return;
                SyncCourseNavigation(courses, folders);
                SyncCourseCards(courses);
                UpdateCrumbs();
                refreshingSidebar = false;
            }
            SetHeaderIcon();
            if (IsSearching)
            {
                await SearchNow(ct, version);
                return;
            }
            if (current == null)
            {
                RememberDirectory();
                renderedDirectory = null;
                overview.Visibility = Visibility.Visible;
                files.Visibility = Visibility.Collapsed;
                title.Text = semester == null ? "课程概览" : $"{semester} · 课程概览";
                entries = [];
                files.ItemsSource = null;
                viewReady = true;
                status.Text = $"{courseCards.Count} 门课程";
                return;
            }
            var path = current;
            var found = await Task.Run(() => ws.Browse(path, ct), ct);
            ct.ThrowIfCancellationRequested();
            if (version != refreshVersion || current != path || closed || page != PageKind.Browser) return;
            entries = found;
            title.Text = Path.GetFileName(course ?? current);
            RenderEntries();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(loadCts, request))
            {
                loadCts = null;
                loadingDelay.Stop();
                loadIndicator.Visibility = Visibility.Collapsed;
                if (!closed)
                {
                    files.IsHitTestVisible = viewReady;
                    UpdateCommands();
                }
            }
        }
    }

    async Task Navigate(string? path, bool history = true)
    {
        if (busy)
            return;
        CancelInlineEdit(); page = PageKind.Browser; ++managementVersion;
        // Cancel the previous visual/navigation commit before any await. This does not cancel file
        // operations.
        var ticket = BeginNavigation();
        string? oldCourse = course;
        bool returning = path == null && current != null;
        if (path != null)
        {
            ws.Guard.Check(path);
            if (ws.Relative(path).Split(Path.DirectorySeparatorChar).Length < 2)
            {
                path = null;
                returning = current != null;
            }
        }
        bool shared = false;
        string? sharedPath = returning ? oldCourse : path;
        if (returning && oldCourse != null && !IsSearching)
        {
            shared = motion.PrepareConnected("CourseIcon", heroIcon);
            if (shared && current == oldCourse)
                motion.PrepareConnected("CourseTitle", title);
        }
        else if (current == null && path != null && !IsSearching)
        {
            var parts = ws.Relative(path).Split(Path.DirectorySeparatorChar);
            if (parts.Length == 2)
            {
                var elements = CardElements(path);
                shared = motion.PrepareConnected("CourseIcon", elements.Icon);
                if (shared)
                    motion.PrepareConnected("CourseTitle", elements.Title);
            }
        }
        ResetSearchForNavigation();
        if (path != null)
        {
            var parts = ws.Relative(path).Split(Path.DirectorySeparatorChar);
            title.Text = parts[1];
            foreach (var view in courseViews.Values)
                view.Header.Select(string.Equals(view.Path, Path.Combine(ws.Courses, parts[0], parts[1]), StringComparison.OrdinalIgnoreCase));
            if (semester != parts[0]) await RefreshSemesters(parts[0]);
            if (ticket != navigationVersion || closed)
                return;
            semester = parts[0];
            course = Path.Combine(ws.Courses, parts[0], parts[1]);
        }
        current = path;
        if (path == null)
            course = null;
        if (history)
            nav.Visit(path);
        await Refresh();
        CompleteNavigationMotion(ticket, sharedPath, returning, shared);
    }

    void UpdateCrumbs()
    {
        crumbPaths.Clear();
        List<string> labels = [];
        if (semester != null)
        {
            labels.Add(semester);
            crumbPaths.Add(Path.Combine(ws.Courses, semester));
        }
        if (current != null)
        {
            var p = Path.Combine(ws.Courses, semester!);
            foreach (var part in ws.Relative(current).Split(Path.DirectorySeparatorChar).Skip(1))
            {
                p = Path.Combine(p, part);
                labels.Add(part);
                crumbPaths.Add(p);
            }
        }
        crumbs.ItemsSource = labels;
    }
    // Keep a bounded set of paths, never a reference to a recycled file container.
    readonly Dictionary<string, string> directoryAnchors = new(StringComparer.OrdinalIgnoreCase);
    string? renderedDirectory;
    void RememberDirectory()
    {
        if (renderedDirectory == null || files.ItemsSource is not Entry[] previous ||
            files.ItemsPanelRoot is not ItemsStackPanel panel) return;
        int first = panel.FirstVisibleIndex;
        if (first < 0 || first >= previous.Length) return;
        directoryAnchors.Remove(renderedDirectory);
        if (first == 0) return;
        if (directoryAnchors.Count >= 32) directoryAnchors.Remove(directoryAnchors.Keys.First());
        directoryAnchors[renderedDirectory] = previous[first].FullPath;
    }

    Entry[] Selected() => files.SelectedItems.Cast<Entry>().ToArray();
    void RenderEntries()
    {
        if (current == null && !IsSearching)
            return;
        var ordered = entries.OrderByDescending(e => e.IsDirectory);
        IEnumerable<Entry> result = (sort, descending) switch {
            ("类型", false) => ordered.ThenBy(e => e.Type).ThenBy(e => e.Name),
            ("类型", true) => ordered.ThenByDescending(e => e.Type).ThenBy(e => e.Name),
            ("大小", false) => ordered.ThenBy(e => e.Size),
            ("大小", true) => ordered.ThenByDescending(e => e.Size),
            ("修改日期", false) => ordered.ThenBy(e => e.Modified),
            ("修改日期", true) => ordered.ThenByDescending(e => e.Modified),
            (_, true) => ordered.ThenByDescending(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => ordered.ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        var data = result.ToArray();
        folderCount = data.Count(item => item.IsDirectory);
        var selection = files.SelectedItems.Cast<Entry>().Select(x => x.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var template = Ui.DataTemplate(!IsSearching ? "FileDetailsTemplate" : "SearchDetailsTemplate");
        bool changed = !ReferenceEquals(files.ItemTemplate, template) || files.ItemsSource is not Entry[] previous || !previous.SequenceEqual(data);
        var destination = IsSearching ? null : current;
        bool restore = destination != null && !string.Equals(destination, renderedDirectory, StringComparison.OrdinalIgnoreCase);
        if (changed)
        {
            RememberDirectory();
            files.ItemTemplate = template; files.ItemsSource = data;
            foreach (var item in data.Where(x => selection.Contains(x.FullPath))) files.SelectedItems.Add(item);
        }
        renderedDirectory = destination;
        overview.Visibility = Visibility.Collapsed;
        files.Visibility = Visibility.Visible;
        if (restore && directoryAnchors.TryGetValue(destination!, out var anchor))
        {
            var first = data.FirstOrDefault(item => item.FullPath.Equals(anchor, StringComparison.OrdinalIgnoreCase));
            if (first != null) files.ScrollIntoView(first, ScrollIntoViewAlignment.Leading);
        }
        viewReady = true;
        UpdateSortHeader();
        UpdateStatus(); UpdateCommands();
    }
    int folderCount;
    void UpdateStatus() => status.Text =
        (!IsSearching
            ? $"{folderCount} 个文件夹，{entries.Count - folderCount} 个文件"
            : $"{entries.Count} 个结果" + (searchLimited ? $" · 仅显示前 {UnifiedSearch.ResultLimit} 项" : "")
                + (searchInaccessible > 0 ? $" · {searchInaccessible} 项无法访问" : ""))
        + $" · 已选 {files.SelectedItems.Count} 项";
    void ScheduleSearch(bool immediate = false)
    {
        if (ws == null || closed || busy || loading || composingSearch ||
            page != PageKind.Browser || editingPath != null) return;
        observedQuery = search.Text;
        _ = Safe(() => RefreshView(reloadSidebar: false, debounce: !immediate && IsSearching));
    }

    async Task SearchNow(CancellationToken ct, long version)
    {
        string query = search.Text.Trim(), ext = searchExtensions;
        var rootPath = searchScope switch {
            0 => current,
            1 => course,
            2 => semester == null ? null : Path.Combine(ws.Courses, semester),
            _ => ws.Courses
        };
        rootPath ??= ws.Courses;
        // Snapshot metadata on the UI thread; workers never enumerate the live settings dictionary.
        var styles = new Dictionary<string, CourseStyle>(ws.Settings.Styles, StringComparer.OrdinalIgnoreCase);
        string? filterSemester = searchSemester;
        var found = await Task.Run(() => UnifiedSearch.Run(ws, rootPath, query, ext, filterSemester, styles, ct), ct);
        ct.ThrowIfCancellationRequested();
        if (page != PageKind.Browser || closed || version != refreshVersion) return;
        entries = found.Entries;
        searchLimited = found.Limited;
        searchInaccessible = found.Inaccessible;
        title.Text = query.Length == 0 ? "搜索结果" : $"搜索：{query}";
        RenderEntries();
    }
    async Task OpenSelected()
    {
        foreach (var entry in Selected())
        {
            if (entry.IsDirectory)
            {
                await Navigate(entry.FullPath);
                break;
            }
            ShellService.Open(entry.FullPath);
        }
    }
    void FileContext(object sender, RightTappedRoutedEventArgs e)
    {
        if (editingPath != null || busy || loadCts != null || !viewReady) return;
        var element = e.OriginalSource as DependencyObject;
        Entry? clicked = null;
        while (element != null && element != files)
        {
            if (element is FrameworkElement fe && fe.DataContext is Entry item) { clicked = item; break; }
            element = VisualTreeHelper.GetParent(element);
        }
        var menu = new MenuFlyout();
        void Add(string label, Func<Task> action, bool enabled = true) { var item = Ui.Menu(label, () => _ = Safe(action)); item.IsEnabled = enabled; menu.Items.Add(item); }
        if (clicked == null)
        {
            files.SelectedItems.Clear();
            Add("新建文件夹", NewFolder, current != null && !IsSearching);
            Add("粘贴", Paste, current != null && clipboard.Length > 0 && !IsSearching);
            var sortMenu = new MenuFlyoutSubItem { Text = "排序方式" }; FillSortMenu(sortMenu.Items); menu.Items.Add(sortMenu);
            Add("刷新", Refresh);
        }
        else
        {
            if (!files.SelectedItems.Contains(clicked)) { files.SelectedItems.Clear(); files.SelectedItems.Add(clicked); }
            var selected = Selected();
            Add(clicked.IsDirectory ? "打开文件夹" : "打开", OpenSelected);
            Add("复制", () => { CopySelection(false); return Task.CompletedTask; });
            Add("剪切", () => { CopySelection(true); return Task.CompletedTask; });
            // A folder context pastes inside that folder, never into the unrelated current selection.
            if (clicked.IsDirectory && selected.Length == 1)
                Add("粘贴到此文件夹", () => TransferBatch(clipboard, clicked.FullPath, clipboardMove), clipboard.Length > 0);
            menu.Items.Add(new MenuFlyoutSeparator());
            if (selected.Length == 1) Add("重命名", RenameSelected);
            Add("删除", () => DeletePaths(selected.Select(x => x.FullPath).ToArray()));
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("在资源管理器中显示", () => { foreach (var x in selected) ShellService.Reveal(x.FullPath); return Task.CompletedTask; });
            if (selected.Length == 1) Add("属性", () => { ShellService.Properties(clicked.FullPath, WinRT.Interop.WindowNative.GetWindowHandle(this)); return Task.CompletedTask; });
        }
        menu.ShowAt(files, e.GetPosition(files)); e.Handled = true;
    }
    void OverviewContext(object sender, RightTappedRoutedEventArgs e)
    {
        var el = e.OriginalSource as FrameworkElement;
        while (el != null && el.DataContext is not CourseCard)
            el = VisualTreeHelper.GetParent(el) as FrameworkElement;
        var menu = new MenuFlyout();
        if (el?.DataContext is not CourseCard c)
        {
            menu.Items.Add(Ui.Menu("新建课程", () => _ = Safe(CreateCourse)));
            menu.ShowAt(overview, e.GetPosition(overview)); e.Handled = true; return;
        }
        menu.Items.Add(Ui.Menu("编辑课程", () => _ = Safe(() => EditCourse(c.Path))));
        menu.Items.Add(Ui.Menu("删除课程", () => _ = Safe(() => DeletePaths([c.Path]))));
        menu.ShowAt(overview, e.GetPosition(overview));
        e.Handled = true;
    }
    void CopySelection(bool move)
    {
        clipboard = Selected().Select(e => e.FullPath).ToArray();
        clipboardMove = move;
        UpdateCommands();
    }
    void DragStart(object sender, DragItemsStartingEventArgs e)
    {
        if (editingPath != null || busy || !viewReady) { e.Cancel = true; return; }
        var paths = e.Items.Cast<Entry>().Select(x => x.FullPath).ToArray();
        draggedPaths = paths;
        e.Data.SetText(System.Text.Json.JsonSerializer.Serialize(paths));
        e.Data.RequestedOperation = DataPackageOperation.Move | DataPackageOperation.Copy;
        // The app-specific marker prevents treating arbitrary text as filesystem paths.
        e.Data.Properties["CourseOrganizer"] = true;
    }
    static bool IsCopy(DragEventArgs e) => (e.Modifiers & DragDropModifiers.Control) != 0;
    static bool DropCopies(DragEventArgs e) => !e.DataView.Properties.ContainsKey("CourseOrganizer") || IsCopy(e);
    string? FileDropTarget(DragEventArgs e)
    {
        var node = e.OriginalSource as DependencyObject;
        while (node != null && node != files)
        {
            if (node is FrameworkElement element && element.DataContext is Entry { IsDirectory: true } folder) return folder.FullPath;
            node = VisualTreeHelper.GetParent(node);
        }
        return !IsSearching ? current : null;
    }
    ListViewItem? highlightedDrop;
    string? highlightedDropPath;
    void HighlightFileDrop(string? path)
    {
        fileDropOutline.Visibility = path != null && path == current ? Visibility.Visible : Visibility.Collapsed;
        if (path == highlightedDropPath) return;
        highlightedDropPath = path;
        var entry = path == null || path == current ? null : entries.FirstOrDefault(x => x.IsDirectory && x.FullPath == path);
        var next = entry == null ? null : files.ContainerFromItem(entry) as ListViewItem;
        if (ReferenceEquals(next, highlightedDrop)) return;
        if (highlightedDrop != null) { highlightedDrop.ClearValue(Control.BorderBrushProperty); highlightedDrop.ClearValue(Control.BorderThicknessProperty); }
        highlightedDrop = next;
        if (next != null) { next.BorderBrush = Ui.Resource("AccentFillColorDefaultBrush"); next.BorderThickness = new Thickness(2); }
    }
    void FileDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.None;
        if (busy || dropPending || editingPath != null || (ReferenceEquals(sender, files) && !viewReady)) { ClearDropHighlights(); return; }
        if (e.DataView.Contains(StandardDataFormats.StorageItems) ||
            e.DataView.Properties.ContainsKey("CourseOrganizer"))
        {
            e.AcceptedOperation = DropCopies(e) ? DataPackageOperation.Copy : DataPackageOperation.Move;
            e.DragUIOverride.Caption = DropCopies(e) ? "复制到此位置" : "移动到此位置";
            e.DragUIOverride.IsContentVisible = false;
            if (ReferenceEquals(sender, files))
            {
                var target = FileDropTarget(e);
                if (target == null || draggedPaths.Any(p => string.Equals(p, target, StringComparison.OrdinalIgnoreCase) || PathGuard.Under(target, p))) e.AcceptedOperation = DataPackageOperation.None;
                HighlightFileDrop(e.AcceptedOperation == DataPackageOperation.None ? null : target);
            }
            e.Handled = true;
        }
    }
    async Task<string[]> DropPaths(DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
            return (await e.DataView.GetStorageItemsAsync()).Select(x => x.Path).ToArray();
        if (e.DataView.Properties.ContainsKey("CourseOrganizer"))
            return System.Text.Json.JsonSerializer.Deserialize<string[]>(await e.DataView.GetTextAsync()) ??
                   [];
        return [];
    }

    void AttachDrop(NavigationItemView view, string target)
    {
        var button = view.Button;
        button.AllowDrop = true;
        dropViews.Add(new(view));
        button.DragOver += (s, e) =>
        {
            FileDragOver(s, e);
            if (draggedPaths.Any(p => p.Equals(target, StringComparison.OrdinalIgnoreCase) ||
                                      PathGuard.Under(target, p)))
                e.AcceptedOperation = DataPackageOperation.None;
            view.HighlightDrop(e.AcceptedOperation != DataPackageOperation.None);
        };
        button.DragLeave += (_, _) => view.HighlightDrop(false);
        button.Drop += (_, e) => ReceiveDrop(e, target);
    }

    void FileDrop(object sender, DragEventArgs e) => ReceiveDrop(e, viewReady && editingPath == null ? FileDropTarget(e) : null);
    bool dropPending;
    async void ReceiveDrop(DragEventArgs e, string? target)
    {
        e.Handled = true;
        if (busy || dropPending || target == null) { EndDragFeedback(); return; }
        bool copy = DropCopies(e);
        dropPending = true;
        var d = e.GetDeferral();
        string[] paths = [];
        Exception? error = null;
        EndDragFeedback();
        try
        {
            e.DragUIOverride.IsContentVisible = false;
            e.DragUIOverride.IsCaptionVisible = false;
            e.DragUIOverride.IsGlyphVisible = false;
            paths = await DropPaths(e);
        }
        catch (Exception ex) { error = ex; }
        finally
        {
            EndDragFeedback();
            // End the OS drag session before dialogs, scanning, hashing or copying.
            d.Complete();
        }
        if (!DispatcherQueue.TryEnqueue(() => {
            dropPending = false;
            if (closed) return;
            _ = Safe(async () => {
                if (error != null) throw error;
                await TransferBatch(paths, target!, !copy);
            });
        })) dropPending = false;
    }
    void KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (page != PageKind.Browser || editingPath != null || dialogRequests > 0 || busy) return;
        bool onButton = false;
        for (var node = e.OriginalSource as DependencyObject; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is TextBox or ComboBox) return;
            if (node is Button) onButton = true;
        }
        bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) &
                     Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
        if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            search.Focus(FocusState.Keyboard);
            search.SelectAll();
            return;
        }
        if (onButton && !ctrl && e.Key != VirtualKey.F5) return;
        if (loadCts != null || (!viewReady && e.Key != VirtualKey.F5)) return;
        Func<Task>? action = null;
        bool shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
        if (ctrl && shift && e.Key == VirtualKey.N) { e.Handled = true; _ = Safe(NewFolder); return; }
        if (ctrl)
            action = e.Key switch { VirtualKey.C when copyButton.IsEnabled => () =>
                                    {
                                        CopySelection(false);
                                        return Task.CompletedTask;
                                    },
                                    VirtualKey.X when cutButton.IsEnabled => () =>
                                    {
                                        CopySelection(true);
                                        return Task.CompletedTask;
                                    },
                                    VirtualKey.V when pasteButton.IsEnabled => Paste,
                                    VirtualKey.Z => UndoWithFeedback,
                                    VirtualKey.A when files.Visibility == Visibility.Visible => () =>
                                    {
                                        files.SelectAll();
                                        return Task.CompletedTask;
                                    },
                                    _ => null };
        else
            action = e.Key switch { VirtualKey.Enter => OpenSelected,
                                    VirtualKey.Delete => () =>
                                        DeletePaths(Selected().Select(x => x.FullPath).ToArray()),
                                    VirtualKey.F2 => RenameSelected,
                                    VirtualKey.F5 => Refresh,
                                    VirtualKey.Back => async () =>
                                    {
                                        if (nav.CanBack)
                                            await Navigate(nav.Back(), false);
                                    },
                                    _ => null };
        if (action != null)
        {
            e.Handled = true;
            _ = Safe(action);
        }
    }
}
