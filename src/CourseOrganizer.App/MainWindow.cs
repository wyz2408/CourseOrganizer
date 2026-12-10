using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using CourseOrganizer.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
namespace CourseOrganizer.App;
public sealed partial class MainWindow : Window
{
    Workspace ws = null!;
    FileEngine engine = null!;
    ChangeMonitor? monitor;
    readonly NavigationService nav = new();
    readonly Grid root = new(), layout = new(), main = new();
    readonly ColumnDefinition sidebarColumn = new() { Width = GridLength.Auto };
    readonly ComboBox semesters = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ListView courseNav = new() { SelectionMode = ListViewSelectionMode.None };
    readonly ListView files = new() { SelectionMode = ListViewSelectionMode.Extended,
                                      IsItemClickEnabled = false, CanDragItems = true, AllowDrop = true };
    readonly GridView overview =
        new() { IsItemClickEnabled = true, SelectionMode = ListViewSelectionMode.None };
    readonly TextBlock title = Ui.Text("课程概览", 24), status = Ui.Text("就绪"), progressText = Ui.Text("");
    readonly BreadcrumbBar crumbs = new() { MinWidth = 100, MaxWidth = 280 };
    readonly AutoSuggestBox search = new() { PlaceholderText = "搜索文件名", Width = 180 };
    readonly ComboBox scope =
        new() { Width = 120, ItemsSource = new[] { "当前文件夹", "当前课程", "当前学期", "全部学期" },
                SelectedIndex = 3 };
    readonly TextBox extension = new() { PlaceholderText = "扩展名", Width = 72 };
    readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100 };
    readonly Grid body = new();
    readonly StackPanel emptyState = new() { HorizontalAlignment = HorizontalAlignment.Center,
                                             VerticalAlignment = VerticalAlignment.Center, Spacing = 16 };
    readonly Button cancel;
    readonly Grid sidebarHost = new() { Width = 260 };
    readonly Grid sidebar = new() { Width = 260 };
    readonly Microsoft.UI.Xaml.Controls.TitleBar fusedTitleBar =
        new() { Title = "课程文件整理", Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                IconSource = new FontIconSource { Glyph = "\uE82D" } };
    readonly TextBlock heroIcon = new() { FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 32,
                                          VerticalAlignment = VerticalAlignment.Center };
    readonly Grid pageHeader = new() { ColumnSpacing = 12 };
    readonly Dictionary<string, CourseNavigationView> courseViews = new(StringComparer.OrdinalIgnoreCase);
    readonly List<CourseCard> courseCards = new();
    readonly MotionService motion;
    AppearanceService? appearance;
    bool sidebarOpen = true, suppressSearch;
    long navigationVersion, semesterRefreshVersion;
    string[] draggedPaths = [];

    string? semester, current, course;
    string sort = "名称";
    bool descending, busy, loading, closed;
    long refreshVersion;
    CancellationTokenSource? searchCts, operationCts;
    CancellationTokenSource? loadCts;
    string? searchSemester;
    bool IsSearching => !string.IsNullOrWhiteSpace(search.Text) || !string.IsNullOrWhiteSpace(extension.Text) || searchSemester != null;
    bool searchLimited;
    int searchInaccessible;
    string[] clipboard = [];
    bool clipboardMove;
    List<Entry> entries = [];
    readonly HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> crumbPaths = [];
    public MainWindow()
    {
        Title = "课程文件整理";
        SystemBackdrop = AppearanceService.CreateBackdrop();
        motion = new MotionService(DispatcherQueue);
        cancel = Ui.Button("取消", RequestCancel);
        cancel.Visibility = Visibility.Collapsed;
        Content = root;
        root.Loaded += async (_, _) => await Initialize();
        Closed += (_, _) =>
        {
            closed = true;
            searchCts?.Cancel();
            loadCts?.Cancel();
            progressTimer.Stop(); themeTimer.Stop(); semesterScrollTimer.Stop();
            monitor?.Dispose();
            appearance?.Dispose();
            motion.Dispose();
            foreach (var row in courseViews.Values)
                row.Release();
            if (ws != null)
            {
                try
                {
                    SaveWindow();
                    ws.Save();
                }
                catch
                {
                }
                ws.Dispose();
            }
        };
        AppWindow.Closing += (_, e) =>
        {
            if (busy)
            {
                e.Cancel = true;
                operationCts?.Cancel();
                Info("正在停止文件操作，请等待完成后再关闭窗口。");
            }
        };
        AppWindow.Resize(new SizeInt32(1600, 1000));
    }
    bool initializationStarted, refreshDeferred;
    string startupStage = "准备启动";
    async Task Initialize()
    {
        if (initializationStarted)
            return;
        initializationStarted = true;
        try
        {
            startupStage = "检查数据目录、实例锁与配置";
            ws = await Task.Run(() => new Workspace(AppContext.BaseDirectory));
            startupStage = "初始化文件操作服务";
            engine = new(ws);
            startupStage = "加载应用图标";
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
            fusedTitleBar.IconSource = new BitmapIconSource {
                UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png")), ShowAsMonochrome = false
            };
            BuildUi();
            startupStage = "应用主题与恢复窗口位置";
            ApplyTheme();
            RestoreWindowBounds();
            StartThemeClock();
            sidebar.Width = sidebarHost.Width = Math.Clamp(ws.Settings.Sidebar, 200, 420);
            AppWindow.Changed += (_, e) =>
            {
                if (e.DidSizeChange && AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p &&
                    p.State == Microsoft.UI.Windowing.OverlappedPresenterState.Restored)
                {
                    var s = AppWindow.Size;
                    var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id,
                        Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
                    int minWidth = Math.Min(900, area.Width), minHeight = Math.Min(600, area.Height);
                    if (s.Width < minWidth || s.Height < minHeight)
                        AppWindow.Resize(new SizeInt32(Math.Max(minWidth, s.Width), Math.Max(minHeight, s.Height)));
                }
            };
            startupStage = "读取学期与课程";
            await RefreshSemesters(ws.Settings.Semester);
            nav.Reset();
            await Refresh();
            startupStage = "启动文件系统监听";
            monitor = new(ws.Courses,
                          () => DispatcherQueue.TryEnqueue(() =>
                                                           {
                                                               if (closed)
                                                                   return;
                                                               if (editingPath != null || semesterReordering || semesterEditor.Visibility == Visibility.Visible)
                                                               {
                                                                   refreshDeferred = true;
                                                                   return;
                                                               }
                                                               if (busy) return;
                                                               _ = Safe(async () =>
                                                                        {
                                                                            await RefreshSemesters(semester);
                                                                            await Refresh();
                                                                        });
                                                           }));

        }
        catch (Exception ex)
        {
            ShowStartupFailure(ex);
        }
    }

    void SaveWindow()
    {
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p &&
            p.State == Microsoft.UI.Windowing.OverlappedPresenterState.Restored)
        {
            ws.Settings.Width = AppWindow.Size.Width;
            ws.Settings.Height = AppWindow.Size.Height;
            ws.Settings.X = AppWindow.Position.X;
            ws.Settings.Y = AppWindow.Position.Y;
        }
    }
    // No banners, toast messages or bottom notification boxes.
    void Info(string message, bool warning = false) => System.Diagnostics.Debug.WriteLine(message);
    async Task Safe(Func<Task> action)
    {
        if (closed || semesterReordering) return;
        if (busy)
        {
            Info("请等待当前操作完成，或点击取消。");
            return;
        }
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            Info("操作已取消；已完成项目保留。");
        }
        catch (Exception e)
        {
            if (closed) return;
            var details = new TextBox { Text = e.ToString(), IsReadOnly = true, AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap, MaxHeight = 240, MinWidth = 360 };
            var copy = Ui.Button("复制错误详情", () => {
                try {
                    var data = new Windows.ApplicationModel.DataTransfer.DataPackage(); data.SetText(e.ToString());
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                } catch { }
            });
            await ShowDialogAsync(Dialog("操作未完成", Ui.Stack(Ui.Text(Friendly(e)),
                new Expander { Header = "错误详情", Content = Ui.Stack(details, copy) }), "", "关闭"));
        }
    }
    static string Friendly(Exception e) => e switch {
        IOException { InnerException: System.ComponentModel.Win32Exception native } => e.Message + "\n" + (native.NativeErrorCode switch {
            5 => "没有访问权限。",
            32 or 33 => "文件正被其他程序使用，请关闭后重试。",
            112 => "磁盘空间不足。",
            _ => native.Message
        }),
        UnauthorizedAccessException => "没有操作权限。请检查安装位置或文件权限。",
        System.ComponentModel.Win32Exception => "Windows 无法打开此项目，请检查默认应用关联或文件是否存在。",
        IOException => e.Message,
        _ => "操作未完成：" + e.Message
    };
    async Task Mutate(Func<Task> action)
    {
        if (busy)
        {
            Info("请等待当前操作结束。");
            return;
        }
        busy = true;
        UpdateCommands();
        semesters.IsEnabled = false;
        operationCts = new();
        BeginOperation("正在处理");
        // Only transfers expose cancellation; rename/undo commit atomically through the existing engine.
        cancel.Visibility = Visibility.Collapsed; progressText.Text = "处理中";
        try
        {
            await Task.Run(action);
            Info("操作完成。");
        }
        finally
        {
            EndOperation();
            try { await RefreshSemesters(semester); await Refresh(); }
            finally {
                operationCts.Dispose(); operationCts = null;
                busy = false; semesters.IsEnabled = true; UpdateCommands();
            }
        }
    }
    [Microsoft.UI.Xaml.Data.Bindable]
    public sealed class CourseCard
    {
        public string Path { get; }
        public string Name { get; }
        public string Icon { get; }
        public Brush Color { get; }
        public string Details { get; }
        public Visibility DetailsVisibility => string.IsNullOrWhiteSpace(Details) ? Visibility.Collapsed : Visibility.Visible;

        public CourseCard(string path, string name, string icon, Brush color, string details)
        {
            Path = path;
            Name = name;
            Icon = icon;
            Color = color;
            Details = details;
        }
    }
}
