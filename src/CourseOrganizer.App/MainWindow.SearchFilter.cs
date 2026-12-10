using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    Flyout BuildSearchFilter()
    {
        string[] extensions = ["", "pdf", "doc;docx", "ppt;pptx", "xls;xlsx;csv", "png;jpg;jpeg;gif;bmp;webp;heic", "txt;md", "zip;7z;rar"];
        var types = new ComboBox { Header = "文件类型", ItemsSource = new[] { "全部类型", "PDF", "Word 文档", "演示文稿", "Excel 表格", "图片", "文本", "压缩包" }, MinWidth = 230 };
        var localScope = new ComboBox { Header = "搜索范围", ItemsSource = scope.ItemsSource, MinWidth = 230 };
        var term = new ComboBox { Header = "学期", MinWidth = 230 };
        bool syncing = false;
        types.SelectionChanged += (_, _) => { if (!syncing && types.SelectedIndex >= 0) extension.Text = extensions[types.SelectedIndex]; };
        localScope.SelectionChanged += (_, _) => { if (!syncing) scope.SelectedIndex = localScope.SelectedIndex; };
        term.SelectionChanged += (_, _) => { if (!syncing) { searchSemester = term.SelectedIndex <= 0 ? null : term.SelectedItem as string; ScheduleSearch(); } };
        var filter = new Flyout();
        void Sync()
        {
            syncing = true;
            try {
                var terms = new[] { "全部学期" }.Concat(semesters.ItemsSource as IEnumerable<string> ?? []).ToArray();
                term.ItemsSource = terms;
                term.SelectedIndex = searchSemester == null ? 0 : Math.Max(0, Array.IndexOf(terms, searchSemester));
                types.SelectedIndex = Math.Max(0, Array.IndexOf(extensions, extension.Text));
                localScope.SelectedIndex = scope.SelectedIndex;
            } finally { syncing = false; }
        }
        filter.Content = Ui.Stack(localScope, term, types, Ui.Button("清除筛选", () => {
            suppressSearch = true;
            try { searchSemester = null; extension.Text = ""; scope.SelectedIndex = 3; }
            finally { suppressSearch = false; }
            Sync(); ScheduleSearch();
        }));
        filter.Opening += (_, _) => Sync();
        return filter;
    }
}
