using System.Diagnostics;
using System.Runtime.InteropServices;
namespace CourseOrganizer.App.Services;
public static class ShellService
{
    public static void Open(string p)
    {
        CourseOrganizer.Core.PathGuard.NoLinks(p);
        if (!File.Exists(p) && !Directory.Exists(p))
            throw new IOException("项目已不存在。");
        Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
    }
    public static void Reveal(string p) => Process.Start(
        new ProcessStartInfo("explorer.exe", "/select,\"" + p + "\"") { UseShellExecute = true });
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellExecuteInfo
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string lpVerb;
        public string lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ShellExecuteEx(ref ShellExecuteInfo info);
    public static void Properties(string p, IntPtr window)
    {
        var info = new ShellExecuteInfo { cbSize = Marshal.SizeOf<ShellExecuteInfo>(),
                                          fMask = 0x0000000C,
                                          hwnd = window,
                                          lpVerb = "properties",
                                          lpFile = p,
                                          nShow = 1 };
        if (!ShellExecuteEx(ref info))
            throw new IOException("无法打开系统属性窗口。");
    }
}
