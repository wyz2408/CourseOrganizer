namespace CourseOrganizer.Core;
public sealed class Workspace : IDisposable
{
    public string Data { get; }
    public string Courses { get; }
    public string Trash { get; }
    public string Journal { get; }
    public PathGuard Guard { get; }
    public Settings Settings { get; }
    readonly FileStream lease;
    public Workspace(string installation)
    {
        Data = Path.Combine(Path.GetFullPath(installation), "Data");
        Courses = Path.Combine(Data, "Courses");
        Trash = Path.Combine(Data, "Trash");
        Journal = Path.Combine(Data, "App", "Pending");
        PathGuard.NoLinks(Data);
        foreach (var d in new[] { Data, Courses, Trash, Journal, Path.Combine(Data, "Config") })
            Directory.CreateDirectory(d);
        var probe = Path.Combine(Data, ".write-" + Guid.NewGuid());
        File.WriteAllText(probe, "");
        File.Delete(probe);
        lease = new FileStream(Path.Combine(Data, "App", "instance.lock"), FileMode.OpenOrCreate,
                               FileAccess.ReadWrite, FileShare.None);
        Guard = new(Courses);
        Settings = JsonStore.Read(Path.Combine(Data, "Config", "settings.json"), () => new Settings());
        Settings.Styles =
            new Dictionary<string, CourseStyle>(Settings.Styles, StringComparer.OrdinalIgnoreCase);
    }
    public void Save() => JsonStore.Write(Path.Combine(Data, "Config", "settings.json"), Settings);
    public string Relative(string p) => Path.GetRelativePath(Courses, Guard.Check(p, true));
    public string[] Semesters() => Directories(Courses)
                                       .OrderBy(p =>
                                                {
                                                    var n = Settings.Order.IndexOf(Path.GetFileName(p));
                                                    return n < 0 ? int.MaxValue : n;
                                                })
                                       .ThenBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
                                       .ToArray();
    public string[] Directories(string p, CancellationToken ct = default)
    {
        Guard.Check(p, true);
        return Directory.Exists(p)
                   ? Directory.EnumerateDirectories(p)
                         .Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0 &&
                                     !Path.GetFileName(d).StartsWith(".cfm-"))
                         .Select(d => { ct.ThrowIfCancellationRequested(); return d; })
                         .ToArray()
                   : [];
    }
    public CourseStyle Style(string p) => Settings.Styles.GetValueOrDefault(Relative(p), new CourseStyle());
    public void Style(string p, CourseStyle s)
    {
        Settings.Styles[Relative(p)] = s;
        Save();
    }
    public void Remap(string src, string dst)
    {
        var a = Relative(src);
        var b = Relative(dst);
        foreach (var key in Settings.Styles.Keys
                     .Where(k => k.Equals(a, StringComparison.OrdinalIgnoreCase) ||
                                 k.StartsWith(a + Path.DirectorySeparatorChar,
                                              StringComparison.OrdinalIgnoreCase))
                     .ToArray())
        {
            var value = Settings.Styles[key];
            Settings.Styles.Remove(key);
            Settings.Styles[b + key[a.Length..]] = value;
        }
        if (Path.GetDirectoryName(src) == Courses && Path.GetDirectoryName(dst) == Courses)
        {
            var index = Settings.Order.IndexOf(Path.GetFileName(src));
            if (index >= 0)
                Settings.Order[index] = Path.GetFileName(dst);
            if (Settings.Semester == Path.GetFileName(src))
                Settings.Semester = Path.GetFileName(dst);
        }
        Save();
    }
    public Entry Describe(string p)
    {
        var path = Guard.Check(p);
        return DescribeChecked(path, Directory.Exists(path));
    }

    // The caller has validated the parent and rejected reparse points. Metadata only:
    // all writes still pass through PathGuard at the point of use.
    internal Entry DescribeChecked(string path, bool directory)
    {
        FileSystemInfo info = directory ? new DirectoryInfo(path) : new FileInfo(path);
        var parts = Path.GetRelativePath(Courses, path).Split(Path.DirectorySeparatorChar, 3);
        return new(path, info.Name, directory, info is FileInfo file ? file.Length : 0,
                   info.LastWriteTime, parts[0], parts.ElementAtOrDefault(1) ?? "",
                   parts.ElementAtOrDefault(2) ?? "");
    }

    public List<Entry> Browse(string p, CancellationToken ct = default)
    {
        List<Entry> result = [];
        foreach (var path in Directory.EnumerateFileSystemEntries(Guard.Check(p, true)))
        {
            ct.ThrowIfCancellationRequested();
            if (Path.GetFileName(path).StartsWith(".cfm-", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) == 0)
                    result.Add(DescribeChecked(path, (attributes & FileAttributes.Directory) != 0));
            }
            catch (FileNotFoundException) { } // Renamed or deleted during enumeration.
            catch (DirectoryNotFoundException) { }
        }
        return result;
    }

    public List<Entry> Search(string root, string keyword, string extension, CancellationToken ct)
    {
        Guard.Check(root, true);
        List<Entry> result = [];
        Stack<string> todo = new();
        todo.Push(root);
        while (todo.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var p in Directory.EnumerateFileSystemEntries(folder))
                {
                    ct.ThrowIfCancellationRequested();
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0 ||
                        Path.GetFileName(p).StartsWith(".cfm-"))
                        continue;
                    if (Directory.Exists(p))
                        todo.Push(p);
                    if (Path.GetFileName(p).Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                        (string.IsNullOrWhiteSpace(extension) ||
                         Path.GetExtension(p).Equals("." + extension.Trim().TrimStart('.'),
                                                     StringComparison.OrdinalIgnoreCase)))
                        result.Add(Describe(p));
                }
            }
            catch (UnauthorizedAccessException)
            { /* Caller displays scan warning. */
            }
            catch (DirectoryNotFoundException)
            {
            }
        }
        return result;
    }
    public void Dispose() => lease.Dispose();
}
