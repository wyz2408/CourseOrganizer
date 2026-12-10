namespace CourseOrganizer.Core;
public sealed class PathGuard(string root)
{
    public string Root { get; } = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
    public static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
    public static bool Under(string p, string root) => Path.GetFullPath(p).StartsWith(
        Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);
    public string Check(string path, bool allowRoot = false)
    {
        var p = Path.GetFullPath(path);
        if (!(allowRoot && string.Equals(p, Root, StringComparison.OrdinalIgnoreCase)) && !Under(p, Root))
            throw new IOException("路径超出允许范围。");
        NoLinks(p);
        return p;
    }
    public static void NoLinks(string path)
    {
        for (var p = Path.GetFullPath(path); !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            try
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("不支持符号链接、目录联接点或云占位符：" + p);
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
        }
    }
    public static string Name(string name)
    {
        name = name.Trim();
        var invalid = "<>:\"/\\|?*";
        if (name.Length == 0 || name.Length > 240 || name is "." or ".." || name.EndsWith('.') ||
            name.EndsWith(' ') || name.Any(c => c < 32 || invalid.Contains(c)) ||
            name.StartsWith(".cfm-", StringComparison.OrdinalIgnoreCase))
            throw new IOException("名称为空、过长或包含 Windows 不支持的字符。");
        var stem = name.Split('.') [0].ToUpperInvariant();
        if (new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Contains(stem) ||
            System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(COM|LPT)[1-9¹²³]$"))
            throw new IOException("不能使用 Windows 保留设备名称。");
        return name;
    }
    public static IEnumerable<string> Walk(string path)
    {
        NoLinks(path);
        yield return path;
        if (!Directory.Exists(path))
            yield break;
        foreach (var child in Directory.EnumerateFileSystemEntries(path))
            foreach (var item in Walk(child))
                yield return item;
    }
    public static void MoveRaw(string src, string dst)
    {
        NoLinks(src);
        NoLinks(dst);
        if (Directory.Exists(src))
            Directory.Move(src, dst);
        else
            File.Move(src, dst);
    }
    public static void DeleteRaw(string p)
    {
        foreach (var _ in Walk(p))
        {
        }
        if (Directory.Exists(p))
            Directory.Delete(p, true);
        else
            File.Delete(p);
    }
}
