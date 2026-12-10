namespace CourseOrganizer.Core;
public sealed class NavigationService
{
    readonly List<string?> entries = [];
    int index = -1;
    public string? Current => index >= 0 ? entries[index] : null;
    public bool CanBack => index > 0;
    public bool CanForward => index + 1 < entries.Count;
    public void Reset()
    {
        entries.Clear();
        entries.Add(null);
        index = 0;
    }
    public void Visit(string? path)
    {
        if (index >= 0 && Current == path)
            return;
        if (CanForward)
            entries.RemoveRange(index + 1, entries.Count - index - 1);
        entries.Add(path);
        index = entries.Count - 1;
    }
    public string? Back()
    {
        if (CanBack)
            index--;
        return Current;
    }
    public string? Forward()
    {
        if (CanForward)
            index++;
        return Current;
    }
}
