using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    void ClearFilters()
    {
        searchSemester = null;
        searchExtensions = "";
        searchScope = 3;
    }

    bool HasFilters => searchSemester != null || searchExtensions.Length > 0 || searchScope != 3;

    void UpdateEmptyState()
    {
        bool empty = page == PageKind.Browser && loadCts == null && viewReady &&
            (IsSearching || current != null ? entries.Count == 0 : courseCards.Count == 0);
        emptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (!empty) return;
        emptyAction.IsEnabled = !busy;
        emptyGlyph.Glyph = IsSearching ? "\uE721" : current != null ? "\uE8B7" : "\uE8F1";
        emptyTitle.Text = IsSearching ? "没有匹配的结果" : current != null ? "文件夹为空" :
            semester == null ? "暂无学期" : "暂无课程";
        emptyAction.Content = IsSearching ? (HasFilters ? "清除筛选" : "清空搜索") :
            current != null ? "新建文件夹" : semester == null ? "新建学期" : "新建课程";
    }

    async Task EmptyAction()
    {
        if (page != PageKind.Browser || loadCts != null) return;
        if (IsSearching)
        {
            if (HasFilters) ClearFilters();
            else ResetSearchForNavigation();
            search.Focus(FocusState.Keyboard);
            await RefreshView(reloadSidebar: false);
        }
        else if (current != null) await NewFolder();
        else if (semester != null) await CreateCourse();
        else
        {
            await ManageSemesters();
            if (page == PageKind.Semesters && !closed) ShowSemesterEditor(null);
        }
    }

    Flyout BuildSearchFilter()
    {
        string[] extensions = ["", "pdf", "doc;docx", "ppt;pptx", "xls;xlsx;csv", "png;jpg;jpeg;gif;bmp;webp;heic", "txt;md", "zip;7z;rar"];
        var types = new ComboBox { Header = "文件类型", ItemsSource = new[] { "全部类型", "PDF", "Word 文档", "演示文稿", "Excel 表格", "图片", "文本", "压缩包" }, MinWidth = 230 };
        var localScope = new ComboBox { Header = "搜索范围", MinWidth = 230 };
        foreach (var label in new[] { "当前文件夹", "当前课程", "当前学期", "全部学期" })
            localScope.Items.Add(new ComboBoxItem { Content = label });
        var term = new ComboBox { Header = "学期", MinWidth = 230 };
        bool syncing = false;
        types.SelectionChanged += (_, _) => {
            if (syncing || types.SelectedIndex < 0) return;
            searchExtensions = extensions[types.SelectedIndex];
            ScheduleSearch(true);
        };
        localScope.SelectionChanged += (_, _) => {
            if (syncing || localScope.SelectedIndex < 0) return;
            searchScope = localScope.SelectedIndex;
            if (searchScope != 3)
            {
                searchSemester = null;
                syncing = true;
                try { term.SelectedIndex = 0; }
                finally { syncing = false; }
            }
            ScheduleSearch(true);
        };
        term.SelectionChanged += (_, _) => {
            if (syncing || term.SelectedIndex < 0) return;
            searchSemester = term.SelectedIndex == 0 ? null : term.SelectedItem as string;
            if (searchSemester != null)
            {
                searchScope = 3;
                syncing = true;
                try { localScope.SelectedIndex = 3; }
                finally { syncing = false; }
            }
            ScheduleSearch(true);
        };
        var filter = new Flyout();
        void Sync()
        {
            syncing = true;
            try {
                ((ComboBoxItem)localScope.Items[0]).IsEnabled = current != null;
                ((ComboBoxItem)localScope.Items[1]).IsEnabled = course != null;
                ((ComboBoxItem)localScope.Items[2]).IsEnabled = semester != null;
                var terms = new[] { "全部学期" }.Concat(semesters.ItemsSource as IEnumerable<string> ?? []).ToArray();
                term.ItemsSource = terms;
                term.SelectedIndex = searchSemester == null ? 0 : Math.Max(0, Array.IndexOf(terms, searchSemester));
                types.SelectedIndex = Math.Max(0, Array.IndexOf(extensions, searchExtensions));
                localScope.SelectedIndex = searchScope;
            } finally { syncing = false; }
        }
        filter.Content = Ui.Stack(localScope, term, types, Ui.Button("清除筛选", () => {
            ClearFilters();
            Sync(); ScheduleSearch(true);
        }));
        filter.Opening += (_, _) => Sync();
        return filter;
    }
}
