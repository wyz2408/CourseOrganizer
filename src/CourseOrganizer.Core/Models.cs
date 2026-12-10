namespace CourseOrganizer.Core;
public record CourseStyle(string Icon = "📚", string Color = "#0078D4", string Teacher = "", decimal? Credits = null);
public sealed class Settings
{
    public string Theme { get; set; } = "Default";
    public int SunriseMinutes { get; set; } = 420;
    public int SunsetMinutes { get; set; } = 1140;
    public int WindowSizingVersion { get; set; }
    public string? Semester { get; set; }
    public List<string> Order { get; set; } = [];
    public Dictionary<string, CourseStyle> Styles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int Width { get; set; } = 1600;
    public int Height { get; set; } = 1000;
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Sidebar { get; set; } = 260;
}
public record Entry(string FullPath, string Name, bool IsDirectory, long Size, DateTime Modified,
                    string Semester, string Course, string RelativePath, string? Teacher = null, bool IsCourse = false)
{
    public string Type => IsCourse ? "课程" : IsDirectory ? "文件夹" : Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
    public string SizeText => IsDirectory      ? "—"
                              : Size < 1024    ? $"{Size} B"
                              : Size < 1048576 ? $"{Size / 1024d:F1} KB"
                                               : $"{Size / 1048576d:F1} MB";
    public string ModifiedText => Modified.ToString("yyyy-MM-dd HH:mm");
    public string Location => string.Join(" / ", new[] { Semester, Course, RelativePath }.Where(x => !string.IsNullOrEmpty(x)))
        + (string.IsNullOrWhiteSpace(Teacher) ? "" : $" · {Teacher}");
}
public record SearchPage(List<Entry> Entries, bool Limited, int Inaccessible);
public record TrashItem(string Id, string OriginalPath, DateTime DeletedAt, string State = "Prepared",
                        string? RelativeLocation = null, Dictionary<string, CourseStyle>? Styles = null)
{
    public string Name => Path.GetFileName(OriginalPath);
}
public record OperationProgress(string Name, long Completed, long Total, long FilesCompleted = 0,
    long FilesTotal = 0, string Phase = "复制中", bool CanCancel = true);
public record TransferSize(long Bytes, long Files);
public enum ConflictChoice
{
    Replace,
    KeepBoth,
    Skip
}
public record PendingOperation(string Id, string Source, string Target, string Stage, string Phase,
                               bool Move);
public record UndoAction(string Description, Func<Task> Execute);
