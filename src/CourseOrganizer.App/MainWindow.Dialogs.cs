using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly SemaphoreSlim dialogGate = new(1, 1);
    int dialogRequests;
    async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog, CancellationToken ct = default)
    {
        dialogRequests++;
        bool acquired = false;
        try
        {
            await dialogGate.WaitAsync(ct); acquired = true;
            if (closed) return ContentDialogResult.None;
            ct.ThrowIfCancellationRequested();
            using var registration = ct.Register(() => DispatcherQueue.TryEnqueue(() => dialog.Hide()));
            var result = await dialog.ShowAsync();
            ct.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            if (acquired) dialogGate.Release();
            dialogRequests--;
        }
    }
    ContentDialog Dialog(string title, object content, string primary = "确定",
                         string close = "取消") => Ui.Dialog(root.XamlRoot, root.RequestedTheme, title,
                                                             content, primary, close);
    async Task<bool> Confirm(string title, string text) =>
        await ShowDialogAsync(Dialog(title, Ui.Text(text))) == ContentDialogResult.Primary;
    async Task DeletePaths(string[] paths)
    {
        paths = RemoveNested(paths);
        if (paths.Length == 0)
            return;
        string detail = string.Join("\n", paths.Take(8).Select(p => ws.Relative(p)));
        if (paths.Length > 8) detail += $"\n… 另有 {paths.Length - 8} 项";
        if (!await Confirm("移入回收站", detail + "\n\n将所选项目及其内容移入回收站？"))
            return;
        await Mutate(async () =>
                     {
                         foreach (var p in paths)
                         {
                             operationCts!.Token.ThrowIfCancellationRequested();
                             await engine.Delete(p);
                         }
                     });
    }
    static string[] RemoveNested(string[] paths)
    {
        var selected = paths.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return selected.Where(path => {
            for (var parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
                if (selected.Contains(parent)) return false;
            return true;
        }).ToArray();
    }
    async Task TransferBatch(string[] paths, string target, bool move)
    {
        if (paths.Length == 0 || busy) return;
        busy = true; semesters.IsEnabled = false; operationCts = new();
        var ct = operationCts.Token;
        BeginOperation(move ? "正在移动" : "正在复制"); UpdateCommands();
        var sink = activeProgress!;
        int completed = 0, skipped = 0;
        string activeSource = "";
        try
        {
            paths = await Task.Run(() => RemoveNested(paths).Where(p => !move ||
                !string.Equals(Path.GetDirectoryName(p), target, StringComparison.OrdinalIgnoreCase)).ToArray(), ct);
            if (paths.Length == 0) return;
            var sizes = await Task.Run(() => paths.Select(p => { activeSource = p; return FileEngine.Measure(p, ct); }).ToArray(), ct);
            long totalBytes = sizes.Sum(s => s.Bytes), totalFiles = sizes.Sum(s => s.Files);
            long doneBytes = 0, doneFiles = 0;
            ConflictChoice? forRemaining = null;
            for (int index = 0; index < paths.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                activeSource = paths[index];
                string source = activeSource;
                var size = sizes[index];
                var choice = ConflictChoice.Skip;
                var dest = Path.Combine(target, Path.GetFileName(source));
                if (source.Equals(dest, StringComparison.OrdinalIgnoreCase)) choice = ConflictChoice.KeepBoth;
                else if (await Task.Run(() => PathGuard.Exists(dest), ct))
                {
                    if (forRemaining is ConflictChoice remembered) choice = remembered;
                    else
                    {
                        sink.Report(new(Path.GetFileName(source), doneBytes, totalBytes, doneFiles, totalFiles, "等待选择"));
                        var applyAll = new CheckBox { Content = "应用到其余冲突" };
                        var dialog = Dialog("目标存在同名项目",
                            Ui.Stack(Ui.Text(Path.GetFileName(source)), applyAll), "替换", "跳过");
                        dialog.SecondaryButtonText = "保留两份";
                        choice = (await ShowDialogAsync(dialog, ct)) switch {
                            ContentDialogResult.Primary => ConflictChoice.Replace,
                            ContentDialogResult.Secondary => ConflictChoice.KeepBoth,
                            _ => ConflictChoice.Skip
                        };
                        ct.ThrowIfCancellationRequested();
                        if (applyAll.IsChecked == true) forRemaining = choice;
                    }
                }
                long baseBytes = doneBytes, baseFiles = doneFiles, copiedBytes = 0, copiedFiles = 0;
                long batchBytes = totalBytes, batchFiles = totalFiles;
                var reporter = new MappedProgress(p => {
                    if (p.Phase == "复制中") {
                        copiedBytes = Math.Min(p.Completed, size.Bytes);
                        copiedFiles = Math.Min(p.FilesCompleted, size.Files);
                    }
                    sink.Report(new(p.Name, baseBytes + copiedBytes, batchBytes,
                        baseFiles + copiedFiles, batchFiles, p.Phase, p.CanCancel));
                });
                var result = await Task.Run(() => engine.Transfer(source, target, move, choice, reporter, ct), ct);
                if (result == null) { skipped++; totalBytes -= size.Bytes; totalFiles -= size.Files; }
                else { completed++; doneBytes += size.Bytes; doneFiles += size.Files; }
                sink.Report(new(Path.GetFileName(source), doneBytes, totalBytes, doneFiles, totalFiles, "准备下一项"));
            }
        }
        catch (OperationCanceledException) { /* Completed items remain; the engine removes only uncommitted stages. */ }
        catch (Exception ex)
        {
            throw new IOException($"处理失败：{Path.GetFileName(activeSource)}\n已完成 {completed} 项，跳过 {skipped} 项。\n{Friendly(ex)}", ex);
        }
        finally
        {
            // Keep the busy guard through reconciliation; another transfer must not reuse this session.
            EndOperation();
            try
            {
                if (move) clipboard = await Task.Run(() => clipboard.Where(PathGuard.Exists).ToArray());
                await RefreshSemesters(semester);
                await Refresh();
            }
            finally
            {
                operationCts.Dispose(); operationCts = null;
                busy = false; semesters.IsEnabled = true; UpdateCommands(); ResumeWorkspaceRefresh();
            }
        }
    }
    async Task Paste()
    {
        if (current == null)
        {
            Info("请先进入课程目录。");
            return;
        }
        await TransferBatch(clipboard, current, clipboardMove);
    }
}
