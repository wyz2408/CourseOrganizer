using CourseOrganizer.App.Services;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    void SelectCourseNavigation()
    {
        foreach (var view in courseViews.Values)
        {
            view.Header.Select(page == PageKind.Browser && course == view.Path);
            view.SelectFolder(page == PageKind.Browser ? current : null);
        }
    }

    void SyncCourseNavigation(string[] paths, Dictionary<string, string[]> folders)
    {
        foreach (var removed in courseViews.Keys.Except(paths, StringComparer.OrdinalIgnoreCase).ToArray())
        {
            var view = courseViews[removed];
            courseNav.Items.Remove(view);
            view.Release();
            courseViews.Remove(removed);
        }
        for (int index = 0; index < paths.Length; index++)
        {
            var path = paths[index];
            var style = ws.Style(path);
            if (!courseViews.TryGetValue(path, out var view))
            {
                view = new CourseNavigationView(path, Path.GetFileName(path), CourseIcons.Resolve(style.Icon).Glyph,
                                                Ui.Color(style.Color), expanded.Contains(path), motion,
                                                () => _ = Safe(() => Navigate(path)),
                                                open =>
                                                {
                                                    if (open)
                                                        expanded.Add(path);
                                                    else
                                                        expanded.Remove(path);
                                                });
                courseViews[path] = view;
                AttachDrop(view.Header, path);
                var menu = new MenuFlyout();
                menu.Items.Add(Ui.Menu("编辑课程", () => _ = Safe(() => EditCourse(path))));
                menu.Items.Add(Ui.Menu("删除课程", () => _ = Safe(() => DeletePaths([path]))));
                menu.Items.Add(Ui.Menu("打开课程根目录", () => _ = Safe(() =>
                                                                        {
                                                                            ShellService.Open(path);
                                                                            return Task.CompletedTask;
                                                                        })));
                view.Header.Button.ContextFlyout = menu;
            }
            view.Header.Update(Path.GetFileName(path), CourseIcons.Resolve(style.Icon).Glyph, Ui.Color(style.Color));
            view.Header.Select(page == PageKind.Browser && course == path);
            view.SyncFolders(folders[path],
                             folder =>
                             {
                                 var item = new NavigationItemView(
                                     folder, Path.GetFileName(folder), "\uE8B7", null,
                                     () => _ = Safe(() => Navigate(folder)), motion, true);
                                 AttachDrop(item, folder);
                                 return item;
                             },
                             page == PageKind.Browser ? current : null);
            int oldIndex = courseNav.Items.IndexOf(view);
            if (oldIndex != index)
            {
                if (oldIndex >= 0)
                    courseNav.Items.RemoveAt(oldIndex);
                courseNav.Items.Insert(index, view);
            }
        }
    }
    void SyncCourseCards(string[] paths)
    {
        var next = paths
                       .Select(p => {
                           var style = ws.Style(p);
                           var details = new List<string>();
                           if (!string.IsNullOrWhiteSpace(style.Teacher)) details.Add(style.Teacher.Trim());
                           if (style.Credits is decimal credits) details.Add($"{credits} 学分");
                           return new CourseCard(p, Path.GetFileName(p), CourseIcons.Resolve(style.Icon).Glyph,
                                                 Ui.Color(style.Color), string.Join(" · ", details));
                       })
                       .ToArray();
        bool equal =
            next.Length == courseCards.Count &&
            next.Select(
                    (item, index) =>
                        item.Path == courseCards[index].Path && item.Name == courseCards[index].Name &&
                        item.Icon == courseCards[index].Icon && item.Details == courseCards[index].Details &&
                        ((Microsoft.UI.Xaml.Media.SolidColorBrush)item.Color)
                            .Color.Equals(
                                ((Microsoft.UI.Xaml.Media.SolidColorBrush)courseCards[index].Color).Color))
                .All(x => x);
        if (equal)
            return;
        // Keep item/container identity for normal navigation and watcher refresh; rebuild only on actual
        // course changes.
        overview.ItemsSource = null;
        courseCards.Clear();
        courseCards.AddRange(next);
        overview.ItemsSource = courseCards;
    }
}
