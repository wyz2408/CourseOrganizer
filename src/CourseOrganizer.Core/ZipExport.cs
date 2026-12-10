using System.IO.Compression;
namespace CourseOrganizer.Core;

/// <summary>Streaming export; publish the completed archive only after all entries succeed.</summary>
public static class ZipExport
{
    public static async Task Create(string source, string destination, IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        source = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);
        destination = Path.GetFullPath(destination);
        if (PathGuard.Under(destination, source) || string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new IOException("请将 ZIP 保存到课程资料目录之外。");
        PathGuard.NoLinks(source); PathGuard.NoLinks(destination);
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("课程资料目录不存在。");
        long totalBytes = 0, totalFiles = 0, totalDirectories = 0;
        foreach (var path in PathGuard.Walk(source))
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.Exists(path)) totalDirectories++;
            else { totalBytes = checked(totalBytes + new FileInfo(path).Length); totalFiles++; }
        }
        ct.ThrowIfCancellationRequested();
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, ".course-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        long doneBytes = 0, doneFiles = 0, doneDirectories = 0;
        byte[] buffer = new byte[128 * 1024];
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var path in PathGuard.Walk(source))
                    {
                        ct.ThrowIfCancellationRequested();
                        string relative = Path.GetRelativePath(source, path);
                        string entryName = Path.GetFileName(source) + (relative == "." ? "" : "/" + relative.Replace('\\', '/'));
                        if (Directory.Exists(path))
                        {
                            archive.CreateEntry(entryName + "/"); doneDirectories++; continue;
                        }
                        var before = new FileInfo(path);
                        long length = before.Length; var modified = before.LastWriteTimeUtc;
                        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                            buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);
                        var entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
                        var timestamp = new DateTimeOffset(modified, TimeSpan.Zero);
                        if (timestamp.Year is >= 1980 and <= 2107) entry.LastWriteTime = timestamp;
                        using var zipped = entry.Open();
                        long fileBytes = 0;
                        int read;
                        while ((read = await input.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) != 0)
                        {
                            await zipped.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                            fileBytes += read; doneBytes += read;
                            progress?.Report(new(relative, doneBytes, totalBytes, doneFiles, totalFiles, "压缩中"));
                        }
                        var after = new FileInfo(path);
                        if (fileBytes != length || after.Length != length || after.LastWriteTimeUtc != modified)
                            throw new IOException("导出期间文件发生变化，请重试：" + relative);
                        doneFiles++;
                        progress?.Report(new(relative, doneBytes, totalBytes, doneFiles, totalFiles, "压缩中"));
                    }
                }
                await output.FlushAsync(ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            if (doneFiles != totalFiles || doneBytes != totalBytes || doneDirectories != totalDirectories)
                throw new IOException("导出期间目录内容发生变化，请重试。");
            progress?.Report(new("", doneBytes, totalBytes, doneFiles, totalFiles, "正在完成", false));
            PathGuard.NoLinks(destination);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
