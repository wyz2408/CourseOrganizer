using System.Collections.ObjectModel;
using CourseOrganizer.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using CourseOrganizer.App.Views;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    readonly ObservableCollection<SemesterRow> semesterRows = new();
    bool semesterReordering;
    string[] semesterOrderBeforeDrag = [];
    SemesterRow? draggedSemester;
    int semesterInsertion = -1;
    readonly Dictionary<ListViewItem, (Transform? Original, TranslateTransform Preview)> semesterPreviews = new();
    readonly DispatcherTimer semesterScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(32) };
    ScrollViewer? semesterScroller;
    double semesterPointerY, semesterScrollStep;

    void ClearSemesterPreview()
    {
        semesterScrollTimer.Stop();
        semesterScrollStep = 0; semesterInsertion = -1;
        foreach (var entry in semesterPreviews) entry.Key.RenderTransform = entry.Value.Original;
        semesterPreviews.Clear();
    }

    void PreviewSemesterInsertion(double y)
    {
        if (draggedSemester == null) return;
        int from = semesterRows.IndexOf(draggedSemester);
        if (from < 0) return;
        var slots = new List<(int Index, ListViewItem Item, double Top, double Height)>();
        for (int i = 0; i < semesterRows.Count; i++)
        {
            if (semesterList.ContainerFromIndex(i) is not ListViewItem item || item.ActualHeight <= 0) continue;
            // Subtract our preview translation: hit testing always uses stable layout slots.
            double offset = semesterPreviews.TryGetValue(item, out var preview) ? preview.Preview.Y : 0;
            double top = item.TransformToVisual(semesterList).TransformPoint(new Windows.Foundation.Point()).Y - offset;
            slots.Add((i, item, top, item.ActualHeight + item.Margin.Top + item.Margin.Bottom));
        }
        if (slots.Count == 0) return;
        int insertion = slots[^1].Index + 1;
        foreach (var slot in slots)
            if (y < slot.Top + slot.Item.ActualHeight / 2) { insertion = slot.Index; break; }
        int to = Math.Clamp(insertion > from ? insertion - 1 : insertion, 0, semesterRows.Count - 1);
        semesterInsertion = to;
        double height = slots.FirstOrDefault(x => x.Index == from).Height;
        if (height <= 0) height = slots[0].Height;
        foreach (var slot in slots)
        {
            int destination = slot.Index;
            if (slot.Index == from) destination = to;
            else if (from < to && slot.Index > from && slot.Index <= to) destination--;
            else if (to < from && slot.Index >= to && slot.Index < from) destination++;
            if (!semesterPreviews.TryGetValue(slot.Item, out var preview))
            {
                preview = (slot.Item.RenderTransform, new TranslateTransform());
                semesterPreviews.Add(slot.Item, preview);
                slot.Item.RenderTransform = preview.Preview;
            }
            // No dwell timer or queued reflow animation; adjacent rows yield in this frame.
            preview.Preview.Y = (destination - slot.Index) * height;
        }
    }

    static ScrollViewer? SemesterScrollViewer(DependencyObject node)
    {
        if (node is ScrollViewer scroll) return scroll;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var found = SemesterScrollViewer(VisualTreeHelper.GetChild(node, i));
            if (found != null) return found;
        }
        return null;
    }

    void ConfigureSemesterReorder()
    {
        semesterList.CanDragItems = semesterList.AllowDrop = true;
        semesterList.CanReorderItems = false; // Preview immediately; mutate the collection only on drop.
        bool Valid(DragEventArgs e) => semesterReordering && draggedSemester != null &&
            e.DataView.Properties.ContainsKey("CourseOrganizer.Semester");
        semesterList.DragOver += (_, e) => {
            if (!Valid(e)) return;
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.IsCaptionVisible = e.DragUIOverride.IsGlyphVisible = false;
            semesterPointerY = e.GetPosition(semesterList).Y;
            PreviewSemesterInsertion(semesterPointerY);
            semesterScrollStep = semesterPointerY < 32 ? -12 :
                semesterPointerY > semesterList.ActualHeight - 32 ? 12 : 0;
            if (semesterScrollStep == 0) semesterScrollTimer.Stop();
            else semesterScrollTimer.Start();
            e.Handled = true;
        };
        semesterList.DragLeave += (_, e) => {
            var point = e.GetPosition(semesterList);
            if (point.X < 0 || point.Y < 0 || point.X > semesterList.ActualWidth || point.Y > semesterList.ActualHeight)
                ClearSemesterPreview();
        };
        semesterList.Drop += (_, e) => {
            if (!Valid(e)) return;
            PreviewSemesterInsertion(e.GetPosition(semesterList).Y);
            int from = semesterRows.IndexOf(draggedSemester!);
            int to = semesterInsertion;
            ClearSemesterPreview();
            if (from >= 0 && to >= 0 && from != to) semesterRows.Move(from, to);
            e.AcceptedOperation = DataPackageOperation.Move; e.Handled = true;
        };
        semesterScrollTimer.Tick += (_, _) => {
            if (!semesterReordering || closed || page != PageKind.Semesters) { ClearSemesterPreview(); return; }
            semesterScroller ??= SemesterScrollViewer(semesterList);
            if (semesterScroller != null)
                semesterScroller.ChangeView(null, Math.Clamp(semesterScroller.VerticalOffset + semesterScrollStep,
                    0, semesterScroller.ScrollableHeight), null, true);
            PreviewSemesterInsertion(semesterPointerY);
        };
        semesterList.Unloaded += (_, _) => ClearSemesterPreview();
        semesterList.ContainerContentChanging += (_, e) => {
            if (e.ItemContainer is ListViewItem item && semesterPreviews.Remove(item, out var preview))
                item.RenderTransform = preview.Original;
        };
        semesterList.DragItemsStarting += (_, e) => {
            if (busy || semesterReordering || semesterEditor.Visibility == Visibility.Visible) { e.Cancel = true; return; }
            semesterOrderBeforeDrag = semesterRows.Select(x => x.Name).ToArray();
            draggedSemester = e.Items.OfType<SemesterRow>().FirstOrDefault();
            if (draggedSemester == null) { e.Cancel = true; return; }
            e.Data.Properties["CourseOrganizer.Semester"] = true;
            e.Data.RequestedOperation = DataPackageOperation.Move;
            semesterReordering = true; ++managementVersion; ++semesterRefreshVersion;
        };
        semesterList.DragItemsCompleted += async (_, _) => {
            draggedSemester = null;
            ClearSemesterPreview();
            if (!semesterReordering) return;
            var order = semesterRows.Select(x => x.Name).ToList();
            // Keep the collection and containers; do not scan directories after a normal reorder.
            semesterReordering = false;
            await Safe(async () => {
                try
                {
                    if (!order.SequenceEqual(semesterOrderBeforeDrag))
                    {
                        semesterReordering = true; busy = true; semesters.IsEnabled = false;
                        UpdateCommands();
                        var settings = ws.Settings;
                        var snapshot = new Settings {
                            Theme = settings.Theme, Semester = settings.Semester, Order = order,
                            SunriseMinutes = settings.SunriseMinutes, SunsetMinutes = settings.SunsetMinutes,
                            WindowSizingVersion = settings.WindowSizingVersion,
                            Styles = new(settings.Styles, StringComparer.OrdinalIgnoreCase),
                            Width = settings.Width, Height = settings.Height, X = settings.X, Y = settings.Y, Sidebar = settings.Sidebar
                        };
                        try
                        {
                            try
                            {
                                await Task.Run(() => JsonStore.Write(Path.Combine(ws.Data, "Config", "settings.json"), snapshot));
                            }
                            catch
                            {
                                // Only a failed write rolls back order. A later UI failure must not
                                // undo memory state after the new order is already on disk.
                                for (int i = 0; i < semesterOrderBeforeDrag.Length; i++)
                                {
                                    int from = semesterRows.ToList().FindIndex(x => x.Name == semesterOrderBeforeDrag[i]);
                                    if (from >= 0 && from != i) semesterRows.Move(from, i);
                                }
                                throw;
                            }
                            settings.Order = order;
                            ++semesterRefreshVersion; loading = true;
                            try { semesters.ItemsSource = order.ToArray(); semesters.SelectedItem = semester; }
                            finally { loading = false; }
                        }
                        finally { semesterReordering = false; busy = false; semesters.IsEnabled = true; UpdateCommands(); }
                    }
                }
                finally
                {
                    if (refreshDeferred)
                    {
                        refreshDeferred = false;
                        await RefreshSemesters(semester); await Refresh();
                    }
                }
            });
        };
    }
}
