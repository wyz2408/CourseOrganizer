using CourseOrganizer.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
namespace CourseOrganizer.App.Views;
// Distinct folder silhouette and high-contrast type badges; no per-row shell I/O.
public sealed class FileTypeIcon : UserControl
{
    public FileTypeIcon()
    {
        Width = 36; Height = 36; IsHitTestVisible = false;
        DataContextChanged += (_, _) => Render();
    }
    void Render()
    {
        if (DataContext is not Entry item) { Content = null; return; }
        if (item.IsDirectory)
        {
            Content = new FontIcon { Glyph = "\uE8B7", FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 30, Foreground = Ui.Color("#D89B28") };
            return;
        }
        var ext = System.IO.Path.GetExtension(item.Name).ToLowerInvariant();
        var (label, color) = ext switch {
            ".pdf" => ("PDF", "#C83C3C"), ".doc" or ".docx" => ("W", "#2263B5"),
            ".ppt" or ".pptx" => ("P", "#BC512D"), ".xls" or ".xlsx" or ".csv" => ("X", "#247844"),
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" => ("IMG", "#7350AC"),
            ".zip" or ".7z" or ".rar" => ("ZIP", "#856136"),
            ".mp4" or ".mov" => ("VID", "#97458C"), ".mp3" or ".wav" => ("音", "#984C84"),
            ".cs" or ".py" or ".cpp" or ".html" or ".js" => ("</>", "#327A80"),
            _ => (string.IsNullOrEmpty(ext) ? "FILE" : ext.TrimStart('.').ToUpperInvariant()[..Math.Min(4, ext.Length - 1)], "#647386")
        };
        Content = new Border { CornerRadius = new CornerRadius(5), Background = Ui.Color(color),
            Margin = new Thickness(3, 1, 3, 1), Child = new TextBlock { Text = label, FontSize = label.Length > 3 ? 8 : 10,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Ui.Color("#FFFFFF"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
    }
}
