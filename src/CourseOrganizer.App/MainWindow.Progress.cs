using CourseOrganizer.Core;
using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly TextBlock operationTitle = Ui.Text("正在处理", 16), operationCount = Ui.Text("");
    readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly DispatcherTimer operationDelay = new() { Interval = TimeSpan.FromMilliseconds(150) };
    LatestProgress? activeProgress;
    sealed class LatestProgress : IProgress<OperationProgress>
    {
        OperationProgress? latest;
        public void Report(OperationProgress value) => Interlocked.Exchange(ref latest, value);
        public OperationProgress? Take() => Interlocked.Exchange(ref latest, null);
    }
    sealed class MappedProgress(Action<OperationProgress> report) : IProgress<OperationProgress>
    { public void Report(OperationProgress value) => report(value); }
    void BeginOperation(string title)
    {
        loadCts?.Cancel(); ++refreshVersion;
        EndDragFeedback();
        operationTitle.Text = title; progressText.Text = "准备中"; operationCount.Text = "";
        progress.Value = 0; progress.IsIndeterminate = true;
        progress.Visibility = cancel.Visibility = Visibility.Visible;
        cancel.Content = "取消"; cancel.IsEnabled = true;
        operationDelay.Stop();
        operationDelay.Start();
        activeProgress = new(); progressTimer.Start();
    }
    void RenderProgress()
    {
        if (!busy || activeProgress?.Take() is not OperationProgress p) return;
        bool copying = p.Phase is "复制中" or "压缩中";
        progress.IsIndeterminate = !copying;
        if (copying) progress.Value = p.Total > 0 ? Math.Clamp(p.Completed * 100d / p.Total, 0, 100)
            : p.FilesTotal > 0 ? Math.Clamp(p.FilesCompleted * 100d / p.FilesTotal, 0, 100) : 0;
        progressText.Text = string.IsNullOrEmpty(p.Name) ? p.Phase : $"{p.Phase} · {p.Name}";
        operationCount.Text = $"{p.FilesCompleted} / {p.FilesTotal} 个文件" +
            (copying ? $" · {Bytes(p.Completed)} / {Bytes(p.Total)} · {progress.Value:F0}%" : "");
        cancel.IsEnabled = p.CanCancel && operationCts?.IsCancellationRequested == false;
    }
    static string Bytes(long n) => n >= 1073741824 ? $"{n / 1073741824d:F1} GB" :
        n >= 1048576 ? $"{n / 1048576d:F1} MB" : n >= 1024 ? $"{n / 1024d:F1} KB" : $"{n} B";
    void EndOperation()
    {
        operationDelay.Stop();
        motion.Stop(operationHost, true);
        progressTimer.Stop(); activeProgress = null;
        operationHost.Visibility = progress.Visibility = cancel.Visibility = Visibility.Collapsed;
        progressText.Text = operationCount.Text = "";
    }
    void RequestCancel()
    {
        operationCts?.Cancel(); cancel.IsEnabled = false; cancel.Content = "正在取消…";
    }
}
