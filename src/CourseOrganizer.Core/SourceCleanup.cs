using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
namespace CourseOrganizer.Core;
/// <summary>Windows source removal uses DELETE-capable handles that deny writes and path
/// replacement.</summary>
internal static class SourceCleanup
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
                                             uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref Disposition data,
                                                  uint size);
    [StructLayout(LayoutKind.Sequential)]
    struct Disposition
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool DeleteFile;
    }
    public static async Task DeleteVerified(string source, string committed)
    {
        var items = PathGuard.Walk(source).ToArray();
        var files = items.Where(File.Exists).ToArray();
        var locked = new List<(string Path, string Suffix, FileStream Stream)>();
        var targetLocks = new List<FileStream>();
        try
        {
            foreach (var path in files)
            {
                PathGuard.NoLinks(path);
                FileStream stream;
                if (OperatingSystem.IsWindows())
                {
                    // GENERIC_READ | DELETE; FILE_SHARE_READ prevents another writer/remover while held.
                    var handle = CreateFileW(path, 0x80010000, 1, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero);
                    if (handle.IsInvalid)
                    {
                        handle.Dispose();
                        throw new IOException(
                            "源文件被占用或没有删除权限。完整目标已保留：" + path,
                            new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                    }
                    stream = new FileStream(handle, FileAccess.Read);
                }
                else
                    stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                locked.Add((path, "", stream));
                foreach (var suffix in NativeFileCopy.Streams(path).Where(s => s.Length > 0))
                    locked.Add((path, suffix,
                                new FileStream(path + suffix, FileMode.Open, FileAccess.Read,
                                               FileShare.Read | FileShare.Delete)));
            }
            // Hash all locked sources against committed bytes before any source deletion.
            foreach (var (path, suffix, stream) in locked)
            {
                var dest =
                    path == source ? committed : Path.Combine(committed, Path.GetRelativePath(source, path));
                PathGuard.NoLinks(dest);
                var target = new FileStream(dest + suffix, FileMode.Open, FileAccess.Read, FileShare.Read);
                targetLocks.Add(target);
                if (!(await SHA256.HashDataAsync(stream)).SequenceEqual(await SHA256.HashDataAsync(target)))
                    throw new IOException("源文件已被外部修改，停止清理来源；目标副本已保留。");
            }
            var now = PathGuard.Walk(source).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if (!items.Order(StringComparer.OrdinalIgnoreCase)
                     .SequenceEqual(now, StringComparer.OrdinalIgnoreCase))
                throw new IOException("来源目录内容发生变化，已保留来源与目标。");
            foreach (var (path, suffix, stream) in locked.Where(x => x.Suffix.Length == 0))
            {
                if (OperatingSystem.IsWindows())
                {
                    var disposition = new Disposition { DeleteFile = true };
                    if (!SetFileInformationByHandle(stream.SafeFileHandle, 4, ref disposition, 4))
                        throw new IOException(
                            "无法移除源文件；完整目标已保留。",
                            new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                }
                else
                    File.Delete(path);
            }
        }
        finally
        {
            foreach (var (_, _, stream) in locked.AsEnumerable().Reverse())
                stream.Dispose();
            foreach (var stream in targetLocks)
                stream.Dispose();
        }
        // Nonrecursive deletion preserves any newly created files.
        foreach (var dir in items.Where(Directory.Exists).OrderByDescending(p => p.Length))
        {
            PathGuard.NoLinks(dir);
            Directory.Delete(dir, false);
        }
    }
}
