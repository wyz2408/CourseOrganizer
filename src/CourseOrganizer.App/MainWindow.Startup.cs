using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace CourseOrganizer.App;

public sealed partial class MainWindow
{
    void ShowStartupFailure(Exception error)
    {
        var details = $"失败阶段：{startupStage}\n" +
                      $"程序目录：{AppContext.BaseDirectory}\n" +
                      $"异常类型：{error.GetType().FullName}\n" +
                      $"错误代码：0x{error.HResult:X8}\n\n{error}";
        System.Diagnostics.Debug.WriteLine(details);

        // Use independent, native controls: the application styles may be the failure source.
        // Reset the partially built layout so the error details cannot be clipped to its title row.
        themeTimer.Stop();
        appearance?.Dispose();
        monitor?.Dispose();
        monitor = null;
        // A failed window must not retain the workspace lease or save partial UI settings on close.
        if (ws != null)
        {
            ws.Dispose();
            ws = null!;
        }
        SetTitleBar(null);
        ExtendsContentIntoTitleBar = false;
        root.Children.Clear();
        root.RowDefinitions.Clear();
        root.ColumnDefinitions.Clear();

        var fileInUse = error is System.IO.IOException &&
                        ((error.HResult & 0xFFFF) == 32 || (error.HResult & 0xFFFF) == 33);
        var message = fileInUse
            ? "文件正在使用中。请关闭其他“课程文件整理”窗口或停止调试后重试。"
            : error is UnauthorizedAccessException
            ? "无法访问所需文件。请检查目录权限。"
            : "启动失败。";
        var detailBox = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, Text = details,
            TextWrapping = TextWrapping.Wrap, MinHeight = 180,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        ScrollViewer.SetVerticalScrollBarVisibility(detailBox, ScrollBarVisibility.Auto);
        var feedback = Ui.Text("");
        var copy = Ui.Button("复制诊断信息", () =>
        {
            try
            {
                var data = new DataPackage();
                data.SetText(details);
                Clipboard.SetContent(data);
                feedback.Text = "已复制诊断信息。";
            }
            catch (Exception)
            {
                feedback.Text = "复制失败，请在上方文本框内按 Ctrl+A、Ctrl+C 手动复制。";
            }
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        actions.Children.Add(copy);
        actions.Children.Add(Ui.Button("关闭", Close));
        var panel = new Grid { Padding = new Thickness(24), RowSpacing = 16 };
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.Children.Add(Ui.Text("无法完成启动", 24));
        var explanation = Ui.Text(message);
        Grid.SetRow(explanation, 1);
        panel.Children.Add(explanation);
        Grid.SetRow(detailBox, 2);
        panel.Children.Add(detailBox);
        Grid.SetRow(actions, 3);
        panel.Children.Add(actions);
        Grid.SetRow(feedback, 4);
        panel.Children.Add(feedback);
        root.Children.Add(panel);
    }
}
