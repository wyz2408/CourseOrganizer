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
        bool Match(string path)
        {
            ct.ThrowIfCancellationRequested();
            var relative = ws.Relative(path);
            var parts = relative.Split(Path.DirectorySeparatorChar);
            if (semester != null && !string.Equals(parts[0], semester, StringComparison.OrdinalIgnoreCase)) return false;
            bool directory = Directory.Exists(path);
            bool isCourse = directory && parts.Length == 2;
            var teacher = isCourse && styles.TryGetValue(relative, out var style) ? style.Teacher : null;
            bool nameMatches = Path.GetFileName(path).Contains(query, StringComparison.CurrentCultureIgnoreCase);
            bool teacherMatches = !string.IsNullOrWhiteSpace(teacher) && teacher.Contains(query, StringComparison.CurrentCultureIgnoreCase);
            if ((!nameMatches && !teacherMatches) || (filters.Count > 0 && (directory || !filters.Contains(Path.GetExtension(path).TrimStart('.'))))) return false;
            if (results.Count == ResultLimit) { limited = true; return true; }
            results.Add(ws.Describe(path) with { Teacher = teacher, IsCourse = isCourse });
            return false;
        }
        // Hold only traversal depth and visible results, not an index of every file.
        bool Scan(string folder, bool includeSelf)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                PathGuard.NoLinks(folder);
                if (includeSelf && Match(folder)) return true;
                foreach (var p in Directory.EnumerateFileSystemEntries(folder))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var attributes = File.GetAttributes(p);
                        if ((attributes & FileAttributes.ReparsePoint) != 0 || Path.GetFileName(p).StartsWith(".cfm-", StringComparison.OrdinalIgnoreCase)) continue;
                        if (semester != null && string.Equals(folder, ws.Courses, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(Path.GetFileName(p), semester, StringComparison.OrdinalIgnoreCase)) continue;
                        if ((attributes & FileAttributes.Directory) != 0) { if (Scan(p, true)) return true; }
                        else if (Match(p)) return true;
                    }
                    catch (UnauthorizedAccessException) { inaccessible++; }
                    catch (IOException) { inaccessible++; }
                }
            }
            catch (UnauthorizedAccessException) { inaccessible++; }
            catch (IOException) { inaccessible++; }
            return false;
        }
        Scan(root, !string.Equals(root, ws.Courses, StringComparison.OrdinalIgnoreCase));
        return new(results, limited, inaccessible);
    }
}
