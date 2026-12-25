namespace CourseOrganizer.Core;
public static class UnifiedSearch
{
    public const int ResultLimit = 5000;
    public static SearchPage Run(Workspace ws, string root, string query, string extensions,
        string? semester, IReadOnlyDictionary<string, CourseStyle> styles, CancellationToken ct)
    {
        root = ws.Guard.Check(root, true);
        var filters = extensions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<Entry>(); int inaccessible = 0; bool limited = false;
        bool Match(string path, bool directory)
        {
            ct.ThrowIfCancellationRequested();
            if (filters.Count > 0 && (directory || !filters.Contains(Path.GetExtension(path).TrimStart('.'))))
                return false;
            bool isCourse = false;
            string? teacher = null;
            if (directory)
            {
                var relative = Path.GetRelativePath(ws.Courses, path);
                int separator = relative.IndexOf(Path.DirectorySeparatorChar);
                if (separator < 0) return false; // Semesters are not file-operation targets.
                isCourse = separator == relative.LastIndexOf(Path.DirectorySeparatorChar);
                if (isCourse && styles.TryGetValue(relative, out var style)) teacher = style.Teacher;
            }
            bool nameMatches = Path.GetFileName(path).Contains(query, StringComparison.CurrentCultureIgnoreCase);
            bool teacherMatches = !string.IsNullOrWhiteSpace(teacher) && teacher.Contains(query, StringComparison.CurrentCultureIgnoreCase);
            if (!nameMatches && !teacherMatches) return false;
            if (results.Count == ResultLimit) { limited = true; return true; }
            results.Add(ws.DescribeChecked(path, directory) with { Teacher = teacher, IsCourse = isCourse });
            return false;
        }
        // Hold only traversal depth and visible results, not an index of every file.
        bool Scan(string folder, bool includeSelf)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                PathGuard.NoLinks(folder);
                if (includeSelf && Match(folder, true)) return true;
                foreach (var p in Directory.EnumerateFileSystemEntries(folder))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var attributes = File.GetAttributes(p);
                        if ((attributes & FileAttributes.ReparsePoint) != 0 || Path.GetFileName(p).StartsWith(".cfm-", StringComparison.OrdinalIgnoreCase)) continue;
                        if ((attributes & FileAttributes.Directory) != 0) { if (Scan(p, true)) return true; }
                        else if (Match(p, false)) return true;
                    }
                    catch (UnauthorizedAccessException) { inaccessible++; }
                    catch (IOException) { inaccessible++; }
                }
            }
            catch (UnauthorizedAccessException) { inaccessible++; }
            catch (IOException) { inaccessible++; }
            return false;
        }
        if (semester != null && root.Equals(ws.Courses, StringComparison.OrdinalIgnoreCase))
        {
            root = ws.Guard.Check(Path.Combine(root, PathGuard.Name(semester)));
            if (!Directory.Exists(root)) return new(results, false, 0);
        }
        if (semester != null && !Path.GetRelativePath(ws.Courses, root).Split(Path.DirectorySeparatorChar)[0]
            .Equals(semester, StringComparison.OrdinalIgnoreCase)) return new(results, false, 0);
        Scan(root, !string.Equals(root, ws.Courses, StringComparison.OrdinalIgnoreCase));
        return new(results, limited, inaccessible);
    }
}
