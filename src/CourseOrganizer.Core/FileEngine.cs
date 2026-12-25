using System.Security.Cryptography;
using System.Text;
namespace CourseOrganizer.Core;
/// <summary>All destructive operations are serialized. The UI must call this service off its
/// dispatcher.</summary>
public sealed class FileEngine(Workspace workspace)
{
    readonly Workspace ws = workspace;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly LinkedList<UndoAction> undo = new();
    public int UndoCount => undo.Count;
    public async Task<T> Run<T>(string kind, string source, string target, Func<Task<T>> action)
    {
        await gate.WaitAsync();
        try { return await action(); }
        finally { gate.Release(); }
    }
    void Push(string text, Func<Task> action)
    {
        undo.AddLast(new UndoAction(text, action));
        while (undo.Count > 30)
            undo.RemoveFirst();
    }
    public Task<string> CreateFolder(string parent, string name) =>
        Run("新建文件夹", parent, name,
            async () =>
            {
                ws.Guard.Check(parent, true);
                var p = ws.Guard.Check(Path.Combine(parent, PathGuard.Name(name)));
                if (PathGuard.Exists(p))
                    throw new IOException("已存在同名项目。");
                Directory.CreateDirectory(p);
                var signature = await Fingerprint(p);
                Push("新建文件夹", async () =>
                                   {
                                       await EnsureUnchanged(p, signature);
                                       ToTrash(p);
                                   });
                return p;
            });
    public Task<string> Rename(string source, string name) =>
        Run("重命名", source, name,
            async () =>
            {
                source = ws.Guard.Check(source);
                var dest = ws.Guard.Check(Path.Combine(Path.GetDirectoryName(source)!, PathGuard.Name(name)));
                if (string.Equals(source, dest, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("名称未改变（首版不支持仅修改大小写）。");
                if (PathGuard.Exists(dest))
                    throw new IOException("已存在同名项目。");
                foreach (var _ in PathGuard.Walk(source))
                {
                }
                var signature = await Fingerprint(source);
                PathGuard.MoveRaw(source, dest);
                ws.Remap(source, dest);
                Push("重命名", async () =>
                               {
                                   await EnsureUnchanged(dest, signature);
                                   if (PathGuard.Exists(source))
                                       throw new IOException("原位置已占用，不能撤销。");
                                   PathGuard.MoveRaw(dest, source);
                                   ws.Remap(dest, source);
                               });
                return dest;
            });
    public Task<TrashItem> Delete(string source) => Run("移入回收站", source, ws.Trash,
                                                        async () =>
                                                        {
                                                            ws.Guard.Check(source);
                                                            var signature = await Fingerprint(source);
                                                            var item = ToTrash(source);
                                                            Push("删除", async () =>
                                                                         {
                                                                             await EnsureUnchanged(
                                                                                 Payload(item), signature);
                                                                             RestoreRaw(item, false);
                                                                         });
                                                            return item;
                                                        });
    string Receipt(TrashItem item) => Path.Combine(ws.Trash, item.Id, "receipt.json");
    public string Payload(TrashItem item)
    {
        if (!Guid.TryParseExact(item.Id, "N", out _))
            throw new IOException("回收站记录无效。");
        var p = Path.Combine(ws.Trash, item.Id, "payload");
        new PathGuard(ws.Trash).Check(p);
        return p;
    }
    TrashItem ToTrash(string source)
    {
        source = ws.Guard.Check(source);
        foreach (var _ in PathGuard.Walk(source))
        {
        }
        var relative = ws.Relative(source);
        var styles = ws.Settings.Styles
                         .Where(kv => kv.Key.Equals(relative, StringComparison.OrdinalIgnoreCase) ||
                                      kv.Key.StartsWith(relative + Path.DirectorySeparatorChar,
                                                        StringComparison.OrdinalIgnoreCase))
                         .ToDictionary(kv => kv.Key, kv => kv.Value);
        var item = new TrashItem(Guid.NewGuid().ToString("N"), source, DateTime.Now,
                                 RelativeLocation: relative, Styles: styles);
        Directory.CreateDirectory(Path.GetDirectoryName(Payload(item))!);
        JsonStore.Write(Receipt(item), item);
        PathGuard.MoveRaw(source, Payload(item));
        // Prepared + existing payload is recoverable even if the next metadata write fails.
        item = item with { State = "Stored" };
        JsonStore.Write(Receipt(item), item);
        foreach (var key in styles.Keys)
            ws.Settings.Styles.Remove(key);
        ws.Save();
        return item;
    }
    public List<TrashItem> ListTrash()
    {
        List<TrashItem> result = [];
        new PathGuard(ws.Data).Check(ws.Trash);
        foreach (var d in Directory.EnumerateDirectories(ws.Trash))
        {
            PathGuard.NoLinks(d);
            var f = Path.Combine(d, "receipt.json");
            if (!File.Exists(f))
                continue;
            var item = JsonStore.Read<TrashItem>(f, () => throw new IOException("缺少回收站记录。"));
            if (Path.GetFileName(d) != item.Id)
                throw new IOException("回收站记录标识不匹配。");
            if (PathGuard.Exists(Payload(item)))
                result.Add(item);
        }
        return result.OrderByDescending(x => x.DeletedAt).ToList();
    }
    string RestoreRaw(TrashItem item, bool keepBoth)
    {
        var original =
            ws.Guard.Check(item.RelativeLocation == null ? item.OriginalPath
                                                         : Path.Combine(ws.Courses, item.RelativeLocation));
        if (PathGuard.Exists(original))
        {
            if (!keepBoth)
                throw new IOException("原位置已占用；可选择保留两份恢复。");
            original = Unique(original);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        PathGuard.MoveRaw(Payload(item), original);
        if (item.Styles != null && item.RelativeLocation != null)
            foreach (var kv in item.Styles)
            {
                if (!kv.Key.Equals(item.RelativeLocation, StringComparison.OrdinalIgnoreCase) &&
                    !kv.Key.StartsWith(item.RelativeLocation + Path.DirectorySeparatorChar,
                                       StringComparison.OrdinalIgnoreCase))
                    throw new IOException("无效的课程图标恢复记录。");
                ws.Settings.Styles[ws.Relative(original) + kv.Key[item.RelativeLocation.Length..]] = kv.Value;
            }
        ws.Save();
        File.Delete(Receipt(item));
        Directory.Delete(Path.GetDirectoryName(Payload(item))!);
        return original;
    }
    public Task<string> Restore(TrashItem item,
                                bool keepBoth) => Run("恢复", item.OriginalPath, item.OriginalPath,
                                                      async () =>
                                                      {
                                                          var p = RestoreRaw(item, keepBoth);
                                                          var sig = await Fingerprint(p);
                                                          Push("恢复", async () =>
                                                                       {
                                                                           await EnsureUnchanged(p, sig);
                                                                           ToTrash(p);
                                                                       });
                                                          return p;
                                                      });
    public Task<bool> Purge(TrashItem item) => Run("永久删除", item.OriginalPath, "",
                                                   () =>
                                                   {
                                                       PathGuard.DeleteRaw(Payload(item));
                                                       File.Delete(Receipt(item));
                                                       Directory.Delete(
                                                           Path.GetDirectoryName(Payload(item))!);
                                                       return Task.FromResult(true);
                                                   });
    public static string Unique(string p)
    {
        var parent = Path.GetDirectoryName(p)!;
        var dir = Directory.Exists(p);
        var stem = dir ? Path.GetFileName(p) : Path.GetFileNameWithoutExtension(p);
        var ext = dir ? "" : Path.GetExtension(p);
        for (int i = 2; i < 100000; i++)
        {
            var next = Path.Combine(parent, $"{stem} ({i}){ext}");
            if (!PathGuard.Exists(next))
                return next;
        }
        throw new IOException("无法生成不重复名称。");
    }
    public Task<string?> Transfer(string source, string targetDirectory, bool move, ConflictChoice conflict,
                                  IProgress<OperationProgress>? progress, CancellationToken ct) =>
        Run(move ? "移动" : "复制", source, targetDirectory,
            async () =>
            {
                source = Path.GetFullPath(source);
                PathGuard.NoLinks(source);
                ws.Guard.Check(targetDirectory);
                if (!PathGuard.Exists(source))
                    throw new IOException("源文件已不存在。");
                if (!Directory.Exists(targetDirectory))
                    throw new IOException("目标文件夹不存在。");
                if (source.Equals(targetDirectory, StringComparison.OrdinalIgnoreCase) ||
                    PathGuard.Under(targetDirectory, source))
                    throw new IOException("不能复制或移动到自身或子目录。");
                // Protect application internals, installation and semester/course structure against arbitrary
                // imports.
                if (source.Equals(ws.Courses, StringComparison.OrdinalIgnoreCase) ||
                    source.Equals(ws.Data, StringComparison.OrdinalIgnoreCase) ||
                    PathGuard.Under(ws.Data, source) ||
                    PathGuard.Under(source, ws.Data) && !PathGuard.Under(source, ws.Courses))
                    throw new IOException("不能导入应用数据、回收站或其父目录。");
                var destination =
                    ws.Guard.Check(Path.Combine(targetDirectory, PathGuard.Name(Path.GetFileName(source))));
                if (source.Equals(destination, StringComparison.OrdinalIgnoreCase) &&
                    (move || conflict != ConflictChoice.KeepBoth))
                    throw new IOException("源和目标相同。");
                if (PathGuard.Exists(destination))
                {
                    if (conflict == ConflictChoice.Replace && PathGuard.Under(source, destination))
                        throw new IOException("不能用子项目替换它的上级目录。请选择保留两份。");
                    if (conflict == ConflictChoice.Skip)
                        return null;
                    if (conflict == ConflictChoice.KeepBoth)
                        destination = Unique(destination);
                }
                ct.ThrowIfCancellationRequested();
                var id = Guid.NewGuid().ToString("N");
                var stage = Path.Combine(targetDirectory, ".cfm-part-" + id);
                var journalPath = Path.Combine(ws.Journal, id + ".json");
                var op = new PendingOperation(id, source, destination, stage, "Copying", move);
                JsonStore.Write(journalPath, op);
                bool committed = false;
                TrashItem? replaced = null;
                try
                {
                    progress?.Report(new(Path.GetFileName(source), 0, 0, Phase: "检查源文件"));
                    var before = await Fingerprint(source, ct);
                    await CopyTree(source, stage, progress, ct);
                    progress?.Report(new(Path.GetFileName(source), 0, 0, Phase: "校验文件"));
                    await EnsureUnchanged(source, before, ct);
                    await EnsureUnchanged(stage, before, ct);
                    ct.ThrowIfCancellationRequested();
                    progress?.Report(new(Path.GetFileName(source), 0, 0, Phase: "提交文件", CanCancel: false));
                    JsonStore.Write(journalPath, op with { Phase = "Verified" });
                    if (PathGuard.Exists(destination))
                    {
                        if (conflict != ConflictChoice.Replace)
                            throw new IOException("目标刚出现同名项目，请重试。");
                        replaced = ToTrash(destination);
                    }
                    ws.Guard.Check(destination);
                    PathGuard.MoveRaw(stage, destination);
                    committed = true;
                    JsonStore.Write(journalPath, op with { Phase = "Committed" });
                    if (move)
                    {
                        // No cancellation during source cleanup: destination is complete and verified.
                        await EnsureUnchanged(source, before);
                        await SourceCleanup.DeleteVerified(source, destination);
                        if (PathGuard.Under(source, ws.Courses))
                            ws.Remap(source, destination);
                    }
                    File.Delete(journalPath);
                    // The staged bytes already match this signature. Undo verifies again before touching them.
                    var finalSignature = before;
                    Push(move ? "移动" : "复制",
                         async () =>
                         {
                             await EnsureUnchanged(destination, finalSignature);
                             if (move)
                             {
                                 if (PathGuard.Exists(source))
                                     throw new IOException("来源位置已占用，不能撤销。");
                                 PathGuard.NoLinks(source);
                                 // Undo cross-volume move uses verified copy before removing managed
                                 // destination.
                                 if (!Directory.Exists(Path.GetDirectoryName(source)))
                                     throw new IOException("来源父目录不存在，不能安全撤销。");
                                 var undoId = Guid.NewGuid().ToString("N");
                                 var undoStage =
                                     Path.Combine(Path.GetDirectoryName(source)!, ".cfm-undo-" + undoId);
                                 var undoJournal = Path.Combine(ws.Journal, undoId + ".json");
                                 var undoOp = new PendingOperation(undoId, destination, source, undoStage,
                                                                   "UndoCopying", true);
                                 JsonStore.Write(undoJournal, undoOp);
                                 bool restored = false;
                                 try
                                 {
                                     await CopyTree(destination, undoStage, null, CancellationToken.None);
                                     await EnsureUnchanged(undoStage, finalSignature);
                                     await EnsureUnchanged(destination, finalSignature);
                                     PathGuard.MoveRaw(undoStage, source);
                                     restored = true;
                                     JsonStore.Write(undoJournal, undoOp with { Phase = "UndoCommitted" });
                                     if (PathGuard.Under(source, ws.Courses))
                                         ws.Remap(destination, source);
                                     ToTrash(destination);
                                     File.Delete(undoJournal);
                                 }
                                 catch
                                 {
                                     if (!restored)
                                     {
                                         if (PathGuard.Exists(undoStage))
                                             PathGuard.DeleteRaw(undoStage);
                                         File.Delete(undoJournal);
                                     }
                                     throw;
                                 }
                             }
                             else
                                 ToTrash(destination);
                             if (replaced != null)
                                 RestoreRaw(replaced, false);
                         });
                    return destination;
                }
                catch (Exception failure)
                {
                    // Never remove a committed destination. A partial source cleanup still has the verified
                    // destination.
                    if (!committed)
                    {
                        if (PathGuard.Exists(stage))
                            PathGuard.DeleteRaw(stage);
                        if (replaced != null && !PathGuard.Exists(destination))
                            RestoreRaw(replaced, false);
                        File.Delete(journalPath);
                    }
                    else throw new IOException("目标文件已完整保留，但后续处理未完成：" + destination + "\n" + failure.Message, failure);
                    throw;
                }
            });
    public static TransferSize Measure(string source, CancellationToken ct)
    {
        long bytes = 0, files = 0;
        foreach (var item in PathGuard.Walk(source))
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(item)) continue;
            files++;
            foreach (var stream in NativeFileCopy.Streams(item))
            {
                ct.ThrowIfCancellationRequested();
                using var data = new FileStream(item + stream, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                bytes = checked(bytes + data.Length);
            }
        }
        return new(bytes, files);
    }
    static async Task CopyTree(string source, string destination, IProgress<OperationProgress>? progress,
                               CancellationToken ct)
    {
        var size = Measure(source, ct);
        long total = size.Bytes, done = 0, filesDone = 0;
        progress?.Report(new(Path.GetFileName(source), 0, total, 0, size.Files));
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destination))!);
        if (drive.IsReady && drive.AvailableFreeSpace < total + 1048576)
            throw new IOException("目标磁盘可用空间不足。");
        foreach (var item in PathGuard.Walk(source))
        {
            ct.ThrowIfCancellationRequested();
            PathGuard.NoLinks(item);
            var target =
                item == source ? destination : Path.Combine(destination, Path.GetRelativePath(source, item));
            PathGuard.NoLinks(target);
            if (Directory.Exists(item))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (OperatingSystem.IsWindows())
            {
                var baseline = done;
                long copiedBytes = 0;
                NativeFileCopy.Copy(item, target,
                                    (copied, length) => {
                                        copiedBytes = copied;
                                        progress?.Report(new(Path.GetFileName(item), baseline + copied,
                                                             Math.Max(total, baseline + length), filesDone, size.Files));
                                    },
                                    ct);
                done += copiedBytes;
            }
            else
            {
                using (var input = new FileStream(
                           item, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024,
                           true)) using (var output =
                                             new FileStream(target, FileMode.CreateNew, FileAccess.Write,
                                                            FileShare.None, 1024 * 1024, true))
                {
                    var buffer = new byte[1024 * 1024];
                    int n;
                    while ((n = await input.ReadAsync(buffer, ct)) > 0)
                    {
                        await output.WriteAsync(buffer.AsMemory(0, n), ct);
                        done += n;
                        progress?.Report(new(Path.GetFileName(item), done, total, filesDone, size.Files));
                    }
                    await output.FlushAsync(ct);
                    output.Flush(true);
                }
            }
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(item));
            filesDone++;
            progress?.Report(new(Path.GetFileName(item), done, total, filesDone, size.Files));
        }
    }
    public static async Task<string> Fingerprint(string p, CancellationToken ct = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var item in PathGuard.Walk(p).Order(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            bool directory = Directory.Exists(item);
            hash.AppendData(
                Encoding.UTF8.GetBytes((directory ? "D:" : "F:") + Path.GetRelativePath(p, item) + "\0"));
            if (directory)
                continue;
            foreach (var suffix in NativeFileCopy.Streams(item))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(suffix + "\0"));
                using var stream = new FileStream(item + suffix, FileMode.Open, FileAccess.Read,
                                                  FileShare.Read, 1024 * 1024, true);
                hash.AppendData(await SHA256.HashDataAsync(stream, ct));
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    static async Task EnsureUnchanged(string p, string signature, CancellationToken ct = default)
    {
        if (!PathGuard.Exists(p) || await Fingerprint(p, ct) != signature)
            throw new IOException("文件状态已改变，为保护资料已停止操作。请检查来源与目标。");
    }
    public Task<bool> Undo() => Run("撤销", "", "",
                                    async () =>
                                    {
                                        var action = undo.Last?.Value ??
                                                     throw new IOException("当前会话没有可撤销操作。");
                                        await action.Execute();
                                        undo.RemoveLast();
                                        return true;
                                    });
}
