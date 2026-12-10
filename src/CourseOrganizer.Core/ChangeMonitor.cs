namespace CourseOrganizer.Core;
public sealed class ChangeMonitor : IDisposable
{
    readonly FileSystemWatcher watcher;
    readonly Timer timer;
    public ChangeMonitor(string root, Action changed)
    {
        timer = new Timer(
            _ => changed(), null, Timeout.Infinite, Timeout.Infinite);
        watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true,
                                                NotifyFilter = NotifyFilters.FileName |
                                                               NotifyFilters.DirectoryName |
                                                               NotifyFilters.LastWrite | NotifyFilters.Size };
        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
        watcher.Error += (_, _) => Debounce();
        watcher.EnableRaisingEvents = true;
    }
    void Changed(object sender, FileSystemEventArgs e)
    {
        if (e.FullPath.Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith(".cfm-", StringComparison.OrdinalIgnoreCase))) return;
        Debounce();
    }
    void Debounce()
    {
        try
        {
            timer.Change(500, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
        }
    }
    public void Dispose()
    {
        watcher.Dispose();
        timer.Dispose();
    }
}
