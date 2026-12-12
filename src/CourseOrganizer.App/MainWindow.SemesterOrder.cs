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
    readonly Border semesterLanding = new() {
        VerticalAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(2),
        CornerRadius = new CornerRadius(10), IsHitTestVisible = false, Visibility = Visibility.Collapsed
    };
    readonly List<(int Index, ListViewItem Item, double Top, double Height)> semesterSlots = new();
    readonly DispatcherTimer semesterScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(32) };
    ScrollViewer? semesterScroller;
    double semesterPointerY, semesterScrollStep;

    void ClearSemesterPreview()
    {
        semesterScrollTimer.Stop();
        semesterScrollStep = 0; semesterInsertion = -1;
        foreach (var entry in semesterPreviews) entry.Key.RenderTransform = entry.Value.Original;
        semesterPreviews.Clear();
        semesterSlots.Clear();
        semesterLanding.Visibility = Visibility.Collapsed;
        semesterScroller = null;
    }

    void PreviewSemesterInsertion(double y)
    {
        if (draggedSemester == null) return;
        int from = semesterRows.IndexOf(draggedSemester);
        if (from < 0) return;
        var slots = semesterSlots;
        slots.Clear();
        // Only realized containers participate. Use unshifted bounds for stable hit tests.
        if (semesterList.ItemsPanelRoot is not Panel panel) return;
        foreach (var child in panel.Children)
        {
            if (child is not ListViewItem item || item.ActualHeight <= 0) continue;
            int index = semesterList.IndexFromContainer(item);
            if (index < 0 || index >= semesterRows.Count) continue;
            double offset = semesterPreviews.TryGetValue(item, out var preview) ? preview.Preview.Y : 0;
            double top = item.TransformToVisual(semesterList).TransformPoint(new Windows.Foundation.Point()).Y - offset;
            slots.Add((index, item, top, item.ActualHeight + item.Margin.Top + item.Margin.Bottom));
        }
        if (slots.Count == 0) return;
        slots.Sort((a, b) => a.Index.CompareTo(b.Index));
        int to = slots[^1].Index < from ? slots[^1].Index + 1 : slots[^1].Index;
        foreach (var slot in slots)
        {
            // Compare the pointer to the row midpoint with a small dead band on reversal.
            int before = slot.Index > from ? slot.Index - 1 : slot.Index;
            double slack = semesterInsertion < 0 ? 0 : semesterInsertion <= before ? 3 : -3;
            if (y >= slot.Top + slot.Item.ActualHeight / 2 + slack) continue;
            to = before;
            break;
        }
        semesterInsertion = to;
        var landing = slots.FirstOrDefault(x => x.Index == to);
        if (landing.Item != null && landing.Top >= 0 && landing.Top + landing.Item.ActualHeight <= semesterList.ActualHeight)
        {
            semesterLanding.Margin = new Thickness(0, landing.Top, 12, 0);
            semesterLanding.Height = landing.Item.ActualHeight;
            semesterLanding.Visibility = Visibility.Visible;
        }
        else semesterLanding.Visibility = Visibility.Collapsed;
        double height = slots.FirstOrDefault(x => x.Index == from).Height;
        if (height <= 0) height = slots[0].Height;
        foreach (var slot in slots)
        {
            double shift = 0;
            if (slot.Index == from && to != from)
                shift = landing.Item != null ? landing.Top - slot.Top : (to - from) * height;
            else if (slot.Index > from && slot.Index <= to) shift = -height;
            else if (slot.Index >= to && slot.Index < from) shift = height;
            if (!semesterPreviews.TryGetValue(slot.Item, out var preview))
            {
                if (shift == 0) continue;
                preview = (slot.Item.RenderTransform, new TranslateTransform());
                semesterPreviews.Add(slot.Item, preview);
                slot.Item.RenderTransform = preview.Preview;
            }
            if (preview.Preview.Y != shift) preview.Preview.Y = shift;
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
            double edge = Math.Min(48, semesterList.ActualHeight / 3);
            double distance = Math.Min(semesterPointerY, semesterList.ActualHeight - semesterPointerY);
            double intensity = edge <= 0 ? 0 : Math.Clamp(1 - distance / edge, 0, 1);
            semesterScrollStep = intensity == 0 ? 0 : (semesterPointerY < edge ? -1 : 1) * (2 + 20 * intensity * intensity);
            if (semesterScrollStep == 0) semesterScrollTimer.Stop();
            else if (!semesterScrollTimer.IsEnabled) semesterScrollTimer.Start();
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
            if (semesterScroller == null) { semesterScrollTimer.Stop(); return; }
            double next = Math.Clamp(semesterScroller.VerticalOffset + semesterScrollStep, 0, semesterScroller.ScrollableHeight);
            if (next == semesterScroller.VerticalOffset) { semesterScrollTimer.Stop(); return; }
            semesterScroller.ChangeView(null, next, null, true);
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
