using CourseOrganizer.Core;
using Microsoft.Windows.Storage.Pickers;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    async Task ExportCoursesZip()
    {
        if (busy || dialogRequests > 0) return;
        busy = true; semesters.IsEnabled = false; UpdateCommands();
        operationCts = new();
        try
        {
            var picker = new FileSavePicker(AppWindow.Id) {
                SuggestedFileName = "课程资料_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"),
                DefaultFileExtension = ".zip", CommitButtonText = "导出",
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeChoices.Add("ZIP 压缩文件", new List<string> { ".zip" });
            var selected = await picker.PickSaveFileAsync();
            if (selected == null || closed) return;
            string destination = selected.Path;
            if (!Path.GetExtension(destination).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择以 .zip 结尾的文件名。");
            if (PathGuard.Under(destination, ws.Data)) throw new IOException("请将 ZIP 保存到应用 Data 目录之外。");
            BeginOperation("正在压缩导出");
            var ct = operationCts.Token; var progress = activeProgress!;
            await Task.Run(() => ZipExport.Create(ws.Courses, destination, progress, ct), ct);
        }
        finally
        {
            EndOperation(); operationCts.Dispose(); operationCts = null;
            busy = false; semesters.IsEnabled = true; UpdateCommands(); ResumeWorkspaceRefresh();
            if (!closed) { await RefreshSemesters(semester); await Refresh(); }
        }
    }
}
