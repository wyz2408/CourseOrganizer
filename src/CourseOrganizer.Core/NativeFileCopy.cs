using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace CourseOrganizer.Core;
internal static class NativeFileCopy
{
    delegate uint ProgressRoutine(long total, long transferred, long streamSize, long streamTransferred,
                                  uint streamNumber, uint reason, IntPtr source, IntPtr target, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool CopyFileExW(string source, string target, ProgressRoutine callback, IntPtr data,
                                   [MarshalAs(UnmanagedType.Bool)] ref bool cancel, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StreamData
    {
        public long Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)]
        public string Name;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr FindFirstStreamW(string file, int level, out StreamData data, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool FindNextStreamW(IntPtr find, out StreamData data);
    [DllImport("kernel32.dll")]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool FindClose(IntPtr find);
    public static string[] Streams(string path)
    {
        if (!OperatingSystem.IsWindows())
            return [""];
        var handle = FindFirstStreamW(path, 0, out var data, 0);
        if (handle == new IntPtr(-1))
        {
            int error = Marshal.GetLastWin32Error();
            if (error is 38 or 87 or 50 or 1)
                return [""]; // No streams or filesystem without stream support.
            throw new IOException("无法检查文件数据流。", new System.ComponentModel.Win32Exception(error));
        }
        try
        {
            List<string> result = [""];
            do
            {
                if (data.Name != "::$DATA")
                    result.Add(data.Name);
            } while (FindNextStreamW(handle, out data));
            if (Marshal.GetLastWin32Error() != 38)
                throw new IOException("文件数据流枚举中断。");
            return result.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally
        {
            FindClose(handle);
        }
    }
    public static void Copy(string source, string destination, Action<long, long> report,
                            CancellationToken ct)
    {
        bool cancel = false;
        ProgressRoutine callback = (total, done, ss, st, sn, reason, sh, dh, data) =>
        {
            report(done, total);
            return ct.IsCancellationRequested ? 1u : 0u;
        };
        // COPY_FILE_FAIL_IF_EXISTS. Windows copies alternate streams as well as the primary stream.
        if (!CopyFileExW(source, destination, callback, IntPtr.Zero, ref cancel, 1))
        {
            ct.ThrowIfCancellationRequested();
            throw new IOException("复制失败：" + Path.GetFileName(source),
                                  new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        }
        var attributes = File.GetAttributes(destination);
        try
        {
            if ((attributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(destination, attributes & ~FileAttributes.ReadOnly);
            using var flush =
                new FileStream(destination, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            flush.Flush(true);
        }
        finally
        {
            File.SetAttributes(destination, attributes);
        }
    }
}
