using CourseOrganizer.Core;
int passed = 0, failed = 0, skipped = 0;
async Task Test(string name, Func<Task> test)
{
    try
    {
        await test();
        passed++;
        Console.WriteLine("PASS " + name);
    }
    catch (SkippedException e)
    {
        skipped++;
        Console.WriteLine("SKIP " + name + ": " + e.Message);
    }
    catch (Exception e)
    {
        failed++;
        Console.WriteLine("FAIL " + name + ": " + e);
    }
}
void Check(bool value, string message = "Assertion failed")
{
    if (!value)
        throw new Exception(message);
}
async Task Throws(Func<Task> action)
{
    try
    {
        await action();
    }
    catch (IOException)
    {
        return;
    }
    throw new Exception("Expected IOException");
}
var root = Path.Combine(Path.GetTempPath(), "课程整理-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var install = Path.Combine(root, "app");
Directory.CreateDirectory(install);
Workspace? ws = null;
try
{
    ws = new Workspace(install);
    var engine = new FileEngine(ws);
    await Test("初始化 Data 结构", () =>
                                   {
                                       Check(Directory.Exists(ws.Courses) && Directory.Exists(ws.Trash) &&
                                             Directory.Exists(ws.Journal));
                                       return Task.CompletedTask;
                                   });
    await Test("拒绝父路径越界",
               () => Throws(() => Task.Run(() => ws.Guard.Check(Path.Combine(ws.Courses, "..", "outside")))));
    await Test("Windows 保留名称", () => Throws(() => Task.Run(() => PathGuard.Name("CON.txt"))));
    await Test("拒绝路径分隔符", () => Throws(() => Task.Run(() => PathGuard.Name("a/b"))));
    var s = await engine.CreateFolder(ws.Courses, "大一上");
    var c = await engine.CreateFolder(s, "高等数学");
    var folder = await engine.CreateFolder(c, "课堂课件");
    await Test("中文目录真实落盘", () =>
                                   {
                                       Check(Directory.Exists(folder));
                                       return Task.CompletedTask;
                                   });
    ws.Style(c, new("∑", "#0078D4"));
    await Test("目录重命名保持文件和图标", async () =>
                                           {
                                               File.WriteAllText(Path.Combine(folder, "Lecture.PDF"),
                                                                 "test资料");
                                               s = await engine.Rename(s, "第一学期");
                                               c = Path.Combine(s, "高等数学");
                                               folder = Path.Combine(c, "课堂课件");
                                               Check(File.Exists(Path.Combine(folder, "Lecture.PDF")));
                                               Check(ws.Style(c).Icon == "∑");
                                           });
    await Test("部分名称和不区分大小写搜索", () =>
                                             {
                                                 Check(ws.Search(c, "LECT", "pdf", default).Count == 1);
                                                 return Task.CompletedTask;
                                             });
    await Test("只搜索名称，不搜索正文", () =>
                                         {
                                             Check(ws.Search(c, "test资料", "", default).Count == 0);
                                             return Task.CompletedTask;
                                         });
    await Test("外部修改直接反映浏览", () =>
                                       {
                                           File.WriteAllText(Path.Combine(c, "外部.txt"), "external");
                                           Check(ws.Browse(c).Any(e => e.Name == "外部.txt"));
                                           return Task.CompletedTask;
                                       });
    await Test("阻止移动到子目录",
               () => Throws(() => engine.Transfer(c, folder, true, ConflictChoice.Skip, null, default)));
    await Test("外部导入移动及哈希完整", async () =>
                                         {
                                             var ext = Path.Combine(root, "导入.txt");
                                             File.WriteAllText(ext, "import");
                                             await engine.Transfer(ext, c, true, ConflictChoice.Skip, null,
                                                                   default);
                                             Check(!File.Exists(ext));
                                             Check(File.ReadAllText(Path.Combine(c, "导入.txt")) == "import");
                                         });
    await Test("移动撤销返回外部来源",
               async () =>
               {
                   await engine.Undo();
                   Check(File.ReadAllText(Path.Combine(root, "导入.txt")) == "import");
                   Check(!File.Exists(Path.Combine(c, "导入.txt")));
               });
    var src = Path.Combine(root, "外部.txt");
    File.WriteAllText(src, "new");
    await Test("同名跳过不覆盖", async () =>
                                 {
                                     var p = await engine.Transfer(src, c, false, ConflictChoice.Skip, null,
                                                                   default);
                                     Check(p == null);
                                     Check(File.ReadAllText(Path.Combine(c, "外部.txt")) == "external");
                                 });
    await Test("同名保留两份", async () =>
                               {
                                   var p = await engine.Transfer(src, c, false, ConflictChoice.KeepBoth, null,
                                                                 default);
                                   Check(p != null && p != Path.Combine(c, "外部.txt"));
                               });
    await Test("替换旧文件进入回收站",
               async () =>
               {
                   await engine.Transfer(src, c, false, ConflictChoice.Replace, null, default);
                   Check(engine.ListTrash().Any(x => x.OriginalPath == Path.Combine(c, "外部.txt")));
                   Check(File.ReadAllText(Path.Combine(c, "外部.txt")) == "new");
               });
    await Test("撤销替换恢复旧内容", async () =>
                                     {
                                         await engine.Undo();
                                         Check(File.ReadAllText(Path.Combine(c, "外部.txt")) == "external");
                                     });
    await Test("取消保留源文件", async () =>
                                 {
                                     using var ct = new CancellationTokenSource();
                                     ct.Cancel();
                                     try
                                     {
                                         await engine.Transfer(src, c, true, ConflictChoice.KeepBoth, null,
                                                               ct.Token);
                                         throw new Exception("Expected cancellation");
                                     }
                                     catch (OperationCanceledException)
                                     {
                                     }
                                     Check(File.ReadAllText(src) == "new");
                                 });
    await Test("文件改变后拒绝撤销", async () =>
                                     {
                                         var p = await engine.Transfer(src, c, false, ConflictChoice.KeepBoth,
                                                                       null, default);
                                         File.AppendAllText(p!, "changed");
                                         await Throws(() => engine.Undo());
                                         Check(File.Exists(p));
                                     });
    TrashItem? item = null;
    await Test("删除课程到专用回收站", async () =>
                                       {
                                           item = await engine.Delete(c);
                                           Check(!Directory.Exists(c));
                                           Check(Directory.Exists(engine.Payload(item)));
                                       });
    await Test("重启回收站持久且撤销历史清空", () =>
                                               {
                                                   ws.Dispose();
                                                   ws = new Workspace(install);
                                                   engine = new FileEngine(ws);
                                                   Check(engine.ListTrash().Any(x => x.Id == item!.Id));
                                                   Check(engine.UndoCount == 0);
                                                   return Task.CompletedTask;
                                               });
    await Test("恢复课程与图标", async () =>
                                 {
                                     await engine.Restore(item!, false);
                                     Check(Directory.Exists(folder));
                                     Check(ws.Style(c).Icon == "∑");
                                 });
    await Test("恢复冲突拒绝覆盖", async () =>
                                   {
                                       var file = Path.Combine(c, "冲突.txt");
                                       File.WriteAllText(file, "old");
                                       var tr = await engine.Delete(file);
                                       File.WriteAllText(file, "new");
                                       await Throws(() => engine.Restore(tr, false));
                                       Check(File.ReadAllText(file) == "new");
                                       var restored = await engine.Restore(tr, true);
                                       Check(File.ReadAllText(restored) == "old");
                                   });
    await Test("恢复时重建父目录", async () =>
                                   {
                                       var parent = await engine.CreateFolder(c, "可重建");
                                       var file = Path.Combine(parent, "a.txt");
                                       File.WriteAllText(file, "a");
                                       var tr = await engine.Delete(file);
                                       Directory.Delete(parent);
                                       await engine.Restore(tr, false);
                                       Check(File.Exists(file));
                                   });
    await Test("跨学期移动课程保留图标",
               async () =>
               {
                   var s2 = await engine.CreateFolder(ws.Courses, "第二学期");
                   var moved = await engine.Transfer(c, s2, true, ConflictChoice.Skip, null, default);
                   Check(moved != null && ws.Style(moved).Icon == "∑");
                   c = moved!;
               });
    await Test("Windows 附加数据流复制与移动",
               async () =>
               {
                   if (!OperatingSystem.IsWindows())
                       throw new SkippedException("仅适用于 Windows NTFS");
                   var file = Path.Combine(root, "ads.txt");
                   File.WriteAllText(file, "main");
                   try
                   {
                       File.WriteAllText(file + ":course-data", "stream");
                   }
                   catch (IOException)
                   {
                       throw new SkippedException("当前文件系统不支持 ADS");
                   }
                   var target = await engine.Transfer(file, c, true, ConflictChoice.Skip, null, default);
                   Check(File.ReadAllText(target + ":course-data") == "stream");
                   Check(!File.Exists(file));
               });
    await Test("被占用文件不能误删",
               async () =>
               {
                   if (!OperatingSystem.IsWindows())
                       throw new SkippedException("Windows 文件共享语义");
                   var file = Path.Combine(root, "locked.txt");
                   File.WriteAllText(file, "locked");
                   using var handle =
                       new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                   await Throws(() => engine.Transfer(file, c, true, ConflictChoice.Skip, null, default));
                   Check(File.Exists(file));
               });
    await Test("最多 30 步撤销", async () =>
                                 {
                                     for (int i = 0; i < 35; i++)
                                         await engine.CreateFolder(c, "测试" + i);
                                     Check(engine.UndoCount == 30);
                                 });
    await Test("永久删除移除回收站记录", async () =>
                                         {
                                             var p = Path.Combine(c, "permanent.txt");
                                             File.WriteAllText(p, "x");
                                             var tr = await engine.Delete(p);
                                             await engine.Purge(tr);
                                             Check(!engine.ListTrash().Any(x => x.Id == tr.Id));
                                         });
    await Test("回收站不进入课程搜索", () =>
                                       {
                                           Check(ws.Search(ws.Courses, "payload", "", default).Count == 0);
                                           return Task.CompletedTask;
                                       });
    await Test("旧课程配置兼容可选字段", () => {
        var legacy = System.Text.Json.JsonSerializer.Deserialize<CourseStyle>("{\"Icon\":\"book\",\"Color\":\"#0078D4\"}");
        Check(legacy != null && string.IsNullOrEmpty(legacy.Teacher) && legacy.Credits == null);
        return Task.CompletedTask;
    });
    await Test("课程教师学分保存重载", () => {
        var value = new CourseStyle("book", "#0078D4", "张老师", 3.5m);
        var metadataFile = Path.Combine(root, "course-metadata.json");
        JsonStore.Write(metadataFile, value);
        Check(JsonStore.Read(metadataFile, () => new CourseStyle()) == value);
        Check(new CourseStyle().Credits == null);
        Check(new CourseStyle(Credits: 0).Credits == 0);
        return Task.CompletedTask;
    });
    await Test("课程元数据随重命名删除恢复保留", async () => {
        var term = await engine.CreateFolder(ws.Courses, "元数据测试");
        var original = await engine.CreateFolder(term, "测试课程");
        var value = new CourseStyle("book", "#0078D4", "李老师", 2.5m);
        ws.Style(original, value);
        var renamed = await engine.Rename(original, "重命名课程");
        Check(ws.Style(renamed) == value);
        var receipt = await engine.Delete(renamed);
        var restored = await engine.Restore(receipt, false);
        Check(ws.Style(restored) == value);
        var saved = JsonStore.Read(Path.Combine(ws.Data, "Config", "settings.json"), () => new Settings());
        Check(saved.Styles[ws.Relative(restored)] == value);
    });
    await Test("定时主题日出日落及跨午夜边界", () => {
        Check(!ThemeSchedule.IsLight(TimeSpan.FromMinutes(419), 420, 1140));
        Check(ThemeSchedule.IsLight(TimeSpan.FromMinutes(420), 420, 1140));
        Check(!ThemeSchedule.IsLight(TimeSpan.FromMinutes(1140), 420, 1140));
        Check(ThemeSchedule.IsLight(TimeSpan.FromMinutes(60), 1200, 360));
        Check(!ThemeSchedule.IsLight(TimeSpan.FromMinutes(720), 1200, 360));
        return Task.CompletedTask;
    });
    await Test("ZIP保留中文目录、空目录和文件内容", async () => {
        var source = Path.Combine(root, "导出资料");
        Directory.CreateDirectory(Path.Combine(source, "秋季", "空课程"));
        var text = "课程资料内容";
        await File.WriteAllTextAsync(Path.Combine(source, "秋季", "课件.txt"), text);
        var destination = Path.Combine(root, "资料.zip");
        await ZipExport.Create(source, destination);
        using var archive = System.IO.Compression.ZipFile.OpenRead(destination);
        Check(archive.GetEntry("导出资料/秋季/空课程/") != null);
        using var stream = archive.GetEntry("导出资料/秋季/课件.txt")!.Open();
        using var reader = new StreamReader(stream);
        Check(await reader.ReadToEndAsync() == text);
        Check(File.Exists(Path.Combine(source, "秋季", "课件.txt")));
        await Throws(() => ZipExport.Create(source, Path.Combine(source, "递归.zip")));
    });
    await Test("ZIP中途取消保留旧目标并清理临时文件", async () => {
        var source = Path.Combine(root, "取消导出"); Directory.CreateDirectory(source);
        await File.WriteAllBytesAsync(Path.Combine(source, "large.bin"), new byte[512 * 1024]);
        var destination = Path.Combine(root, "保留.zip");
        await File.WriteAllTextAsync(destination, "原有文件");
        using var cancelExport = new CancellationTokenSource();
        bool canceled = false;
        try { await ZipExport.Create(source, destination, new CancelExportProgress(cancelExport), cancelExport.Token); }
        catch (OperationCanceledException) { canceled = true; }
        Check(canceled && await File.ReadAllTextAsync(destination) == "原有文件");
        Check(!Directory.EnumerateFiles(root, ".course-export-*.tmp").Any());
    });
    await Test("同目录复制生成副本，撤销只撤销副本", async () => {
        var original = Path.Combine(c, "复习笔记.txt");
        await File.WriteAllTextAsync(original, "原件");
        var duplicate = await engine.Transfer(original, c, false, ConflictChoice.KeepBoth, null, default);
        Check(duplicate == Path.Combine(c, "复习笔记 (2).txt"));
        Check(await File.ReadAllTextAsync(duplicate!) == "原件");
        await engine.Undo();
        Check(!File.Exists(duplicate) && await File.ReadAllTextAsync(original) == "原件");
    });
    await Test("拒绝用同名子项目覆盖祖先目录", async () => {
        var parent = Directory.CreateDirectory(Path.Combine(c, "讲义")).FullName;
        var child = Directory.CreateDirectory(Path.Combine(parent, "讲义")).FullName;
        var note = Path.Combine(child, "笔记.txt");
        await File.WriteAllTextAsync(note, "保留");
        await Throws(() => engine.Transfer(child, c, true, ConflictChoice.Replace, null, default));
        Check(await File.ReadAllTextAsync(note) == "保留");
    });
    await Test("限定学期搜索课程、教师和文件，排除学期根目录", () => {
        var term = Directory.CreateDirectory(Path.Combine(ws.Courses, "搜索测试")).FullName;
        var path = Directory.CreateDirectory(Path.Combine(term, "电路")).FullName;
        ws.Style(path, new CourseStyle(Teacher: "王老师"));
        File.WriteAllText(Path.Combine(path, "习题.PDF"), "题目");
        File.WriteAllText(Path.Combine(c, "习题.PDF"), "其他学期");
        List<Entry> Find(string query, string type = "") =>
            UnifiedSearch.Run(ws, ws.Courses, query, type, "搜索测试", ws.Settings.Styles, default).Entries;
        Check(Find("王老师") is [{ IsCourse: true, Name: "电路" }]);
        Check(Find("习题", "pdf") is [{ Name: "习题.PDF", Course: "电路" }]);
        Check(Find("搜索测试").Count == 0);
        return Task.CompletedTask;
    });
    await Test("导航后退前进", () =>
                               {
                                   var n = new NavigationService();
                                   n.Reset();
                                   n.Visit(c);
                                   n.Visit(Path.Combine(c, "测试0"));
                                   Check(n.Back() == c && n.CanForward);
                                   n.Visit(Path.Combine(c, "测试1"));
                                   Check(!n.CanForward);
                                   return Task.CompletedTask;
                               });
    await Test("链接扫描拒绝越界", async () =>
                                   {
                                       var link = Path.Combine(c, "link");
                                       try
                                       {
                                           Directory.CreateSymbolicLink(link, root);
                                       }
                                       catch (UnauthorizedAccessException)
                                       {
                                           throw new SkippedException("创建符号链接需要 Windows 开发者模式");
                                       }
                                       await Throws(() => Task.Run(() => PathGuard.Walk(link).ToArray()));
                                       Directory.Delete(link);
                                   });
}
finally
{
    ws?.Dispose();
    try
    {
        Directory.Delete(root, true);
    }
    catch
    {
        Console.WriteLine("临时测试目录保留：" + root);
    }
}
Console.WriteLine($"RESULT: {passed} passed, {failed} failed, {skipped} skipped");
return failed == 0 ? 0 : 1;

sealed class SkippedException(string message) : Exception
(message);

sealed class CancelExportProgress(CancellationTokenSource cancellation) : IProgress<OperationProgress>
{
    public void Report(OperationProgress value) { if (value.Completed > 0) cancellation.Cancel(); }
}
