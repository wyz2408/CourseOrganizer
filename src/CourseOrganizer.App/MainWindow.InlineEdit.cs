using System.Runtime.CompilerServices;
using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    string? editingPath;
    TextBox? activeNameEditor;
    TextBlock? activeNameLabel, activeNameError;
    bool committingName;
    readonly ConditionalWeakTable<TextBox, object> wiredEditors = new();
    void FileContainerChanged(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue)
        {
            if (ReferenceEquals(args.ItemContainer, highlightedDrop)) HighlightFileDrop(null);
            if (args.Item is Entry entry && entry.FullPath == editingPath) CancelInlineEdit();
            return;
        }
        Ui.AttachPressFeedback(args.ItemContainer);
        Ui.RoundItem(args.ItemContainer);
        PrepareFileRow(args.ItemContainer);
        if (args.Phase == 0) args.RegisterUpdateCallback((_, next) => {
            if (next.InRecycleQueue) return;
            Ui.RoundItem(next.ItemContainer);
            PrepareFileRow(next.ItemContainer);
        });
    }
    void WireNameEditor(DependencyObject container)
    {
        if (Ui.FindNamed(container, "NameEditor") is not TextBox editor || wiredEditors.TryGetValue(editor, out _)) return;
        wiredEditors.Add(editor, new object());
        bool composing = false;
        editor.TextCompositionStarted += (_, _) => composing = true;
        editor.TextCompositionEnded += (_, _) => composing = false;
        editor.Unloaded += (_, _) => composing = false;
        editor.KeyDown += (_, e) => {
            if (composing) return;
            if (e.Key == VirtualKey.Escape) { e.Handled = true; CancelInlineEdit(); files.Focus(FocusState.Keyboard); }
            else if (e.Key == VirtualKey.Enter) { e.Handled = true; _ = CommitInlineEdit(); }
        };
        editor.LostFocus += (_, _) => { if (ReferenceEquals(activeNameEditor, editor) && !committingName) _ = CommitInlineEdit(); };
    }
    async Task NewFolder()
    {
        if (current == null || page != PageKind.Browser || IsSearching) return;
        CancelInlineEdit();
        var parent = current;
        string? created = null;
        await Mutate(async () => {
            string name = "新建文件夹";
            int i = 2;
            while (PathGuard.Exists(Path.Combine(parent, name))) name = $"新建文件夹 ({i++})";
            created = await engine.CreateFolder(parent, name);
        });
        if (created != null) BeginInlineEdit(created);
    }
    Task RenameSelected()
    {
        if (Selected() is [var entry]) BeginInlineEdit(entry.FullPath);
        return Task.CompletedTask;
    }
    void BeginInlineEdit(string path)
    {
        CancelInlineEdit();
        var entry = (files.ItemsSource as Entry[])?.FirstOrDefault(x => x.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return;
        var ticket = refreshVersion;
        files.SelectedItem = entry; files.ScrollIntoView(entry);
        void Start()
        {
            if (closed || busy || ticket != refreshVersion || page != PageKind.Browser ||
                !Equals(files.SelectedItem, entry)) return;
            if (files.ContainerFromItem(entry) == null) files.UpdateLayout();
            if (files.ContainerFromItem(entry) is not DependencyObject container) return;
            WireNameEditor(container);
            if (Ui.FindNamed(container, "NameEditor") is not TextBox editor) return;
            activeNameLabel = Ui.FindNamed(container, "FileName") as TextBlock;
            activeNameError = Ui.FindNamed(container, "NameError") as TextBlock;
            activeNameEditor = editor; editingPath = path;
            UpdateCommands();
            editor.Text = entry.Name; editor.Visibility = Visibility.Visible;
            if (activeNameLabel != null) activeNameLabel.Visibility = Visibility.Collapsed;
            if (activeNameError != null) { activeNameError.Text = ""; activeNameError.Visibility = Visibility.Collapsed; }
            editor.Focus(FocusState.Programmatic);
            var length = entry.IsDirectory ? entry.Name.Length : Path.GetFileNameWithoutExtension(entry.Name).Length;
            editor.Select(0, length == 0 ? entry.Name.Length : length);
        }
        DispatcherQueue.TryEnqueue(Start);
    }
    void CancelInlineEdit()
    {
        if (editingPath == null) return;
        editingPath = null;
        var editor = activeNameEditor; activeNameEditor = null;
        if (editor != null) { editor.Visibility = Visibility.Collapsed; editor.IsEnabled = true; }
        if (activeNameLabel != null) activeNameLabel.Visibility = Visibility.Visible;
        if (activeNameError != null) activeNameError.Visibility = Visibility.Collapsed;
        activeNameLabel = activeNameError = null;
        if (!closed) UpdateCommands();
        if (refreshDeferred && !committingName && !closed)
        {
            refreshDeferred = false;
            DispatcherQueue.TryEnqueue(() => _ = Safe(async () => { await RefreshSemesters(semester); await Refresh(); }));
        }
    }
    async Task CommitInlineEdit()
    {
        if (committingName || editingPath == null || activeNameEditor == null) return;
        committingName = true;
        var source = editingPath;
        activeNameEditor.IsEnabled = false;
        try
        {
            var name = PathGuard.Name(activeNameEditor.Text);
            if (name == Path.GetFileName(source)) { CancelInlineEdit(); return; }
            var target = Path.Combine(Path.GetDirectoryName(source)!, name);
            if (PathGuard.Exists(target) && !string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) throw new IOException("已存在同名项目，请换一个名称。");
            // Keep the row in place on validation failure; actual mutation uses the existing safe engine.
            await Mutate(() => engine.Rename(source, name));
            CancelInlineEdit(); refreshDeferred = false; await Refresh();
            if (!closed && page == PageKind.Browser && viewReady)
                files.SelectedItem = entries.FirstOrDefault(x => x.FullPath.Equals(target, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            if (activeNameEditor == null) { await Safe(() => Task.FromException(ex)); return; }
            if (activeNameError != null) { activeNameError.Text = Friendly(ex); activeNameError.Visibility = Visibility.Visible; }
            if (activeNameEditor != null) { activeNameEditor.IsEnabled = true; activeNameEditor.Focus(FocusState.Programmatic); }
        }
        finally
        {
            if (activeNameEditor != null) activeNameEditor.IsEnabled = true;
            committingName = false;
            if (editingPath == null && refreshDeferred && !closed)
            {
                refreshDeferred = false;
                await Safe(async () => { await RefreshSemesters(semester); await Refresh(); });
            }
        }
    }
}
