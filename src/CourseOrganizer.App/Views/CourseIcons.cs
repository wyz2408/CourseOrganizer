namespace CourseOrganizer.App.Views;
[Microsoft.UI.Xaml.Data.Bindable]
public sealed class CourseIcon
{
    public string Id { get; }
    public string Name { get; }
    public string Glyph { get; }

    public CourseIcon(string id, string name, string glyph)
    {
        Id = id;
        Name = name;
        Glyph = glyph;
    }
}
public static class CourseIcons
{
    public static readonly CourseIcon[] All = [
        new("general", "通用课程", "\uE82D"), new("math", "数学", "\uE8EF"),
        new("physics", "物理", "\uE945"), new("chemistry", "化学与实验", "\uF196"),
        new("language", "语言", "\uE775"), new("computer", "计算机", "\uE7F8"),
        new("code", "编程", "\uE943"), new("electronics", "电子工程", "\uE950"),
        new("network", "网络通信", "\uE968"), new("data", "数据分析", "\uE9D2"),
        new("biology", "生命科学", "\uE95E"), new("geography", "地理", "\uE774"),
        new("history", "历史", "\uE81C"), new("literature", "文学", "\uE736"),
        new("art", "艺术设计", "\uE790"), new("music", "音乐", "\uE8D6"),
        new("sport", "体育", "\uE805"), new("business", "经济管理", "\uE821"),
        new("project", "课程项目", "\uE8F1"), new("writing", "学术写作", "\uE70F")
    ];
    public static CourseIcon Resolve(string value)
    {
        var id = value switch { "∑" => "math", "⚛" => "physics", "⚗" => "chemistry",
            "文" => "language", "⌨" => "computer", "</>" => "code", "⏚" => "electronics",
            "▣" or "📚" => "general", _ => value };
        return All.FirstOrDefault(x => x.Id == id || x.Glyph == id) ?? All[0];
    }
}
