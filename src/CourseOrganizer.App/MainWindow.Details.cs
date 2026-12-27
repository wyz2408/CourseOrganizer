using CourseOrganizer.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Controls;
namespace CourseOrganizer.App;

public sealed partial class MainWindow
{
    static readonly string[] detailNames = ["名称", "类型", "大小", "修改日期"];
    static readonly double[] detailWidths = [0, 64, 84, 144];
    readonly Grid detailHeader = new() { Padding = new Thickness(12, 0, 12, 0), ColumnSpacing = 12 };
    readonly TextBlock[] sortLabels = new TextBlock[detailNames.Length];
    int visibleColumns = 4;

    void ConfigureDetails()
    {
        for (int i = 0; i < detailNames.Length; i++)
        {
            string key = detailNames[i];
            detailHeader.ColumnDefinitions.Add(new());
            var button = Ui.Button(key, () => ChangeSort(key, sort == key && !descending));
            var label = Ui.Text(key, 12);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            sortLabels[i] = label;
            button.Content = label;
            button.Style = Ui.Style("NavButtonStyle");
            button.Padding = new Thickness(0, 4, 0, 4);
            button.MinWidth = 0;
            button.MinHeight = 32;
            Grid.SetColumn(button, i);
            detailHeader.Children.Add(button);
        }
        files.Header = detailHeader;
        files.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ApplyDetailColumns(detailHeader);
        UpdateSortHeader();
        files.SizeChanged += (_, e) => {
            double width = e.NewSize.Width;
            if (width <= 0) return;
            // Leave space for the icon and the inline editor. Re-expand with a small dead band.
            int count = width >= (visibleColumns >= 4 ? 580 : 600) ? 4 :
                        width >= (visibleColumns >= 3 ? 416 : 436) ? 3 :
                        width >= (visibleColumns >= 2 ? 316 : 336) ? 2 : 1;
            if (count == visibleColumns) return;
            visibleColumns = count;
            ApplyDetailColumns(detailHeader);
            if (files.ItemsPanelRoot is not Panel panel) return;
            foreach (var child in panel.Children)
                if (child is ListViewItem { ContentTemplateRoot: Grid row }) ApplyDetailColumns(row);
        };
    }

    void UpdateSortHeader()
    {
        for (int i = 0; i < detailNames.Length; i++)
        {
            bool active = sort == detailNames[i];
            sortLabels[i].FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            sortLabels[i].Opacity = active ? 1 : .78;
            sortLabels[i].Text = detailNames[i] + (active ? (descending ? " ↓" : " ↑") : "");
            var button = (Button)detailHeader.Children[i];
            AutomationProperties.SetName(button, detailNames[i] + (active ? (descending ? "，降序" : "，升序") : ""));
            ToolTipService.SetToolTip(button, $"按{detailNames[i]}{(active && !descending ? "降序" : "升序")}排列");
        }
    }

    void PrepareFileRow(SelectorItem container)
    {
        if (container.ContentTemplateRoot is Grid row) ApplyDetailColumns(row);
        WireNameEditor(container);
    }

    void ApplyDetailColumns(Grid grid)
    {
        if (grid.ColumnDefinitions.Count != detailNames.Length) return;
        for (int i = 0; i < detailNames.Length; i++)
        {
            grid.ColumnDefinitions[i].Width = i == 0 ? new GridLength(1, GridUnitType.Star)
                : new GridLength(i < visibleColumns ? detailWidths[i] : 0);
        }
        foreach (var child in grid.Children)
        {
            if (child is not FrameworkElement cell) continue;
            cell.Visibility = Grid.GetColumn(cell) < visibleColumns ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
