using Microsoft.UI.Windowing;
using Windows.Graphics;
namespace CourseOrganizer.App;
public sealed partial class MainWindow
{
    void RestoreWindowBounds()
    {
        var settings = ws.Settings;
        var area = settings.X is int x && settings.Y is int y
            ? DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Nearest).WorkArea
            : DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        bool useDefault = settings.WindowSizingVersion < 1;
        int width = useDefault ? (int)Math.Round(area.Width * .84) : settings.Width;
        int height = useDefault ? (int)Math.Round(area.Height * .83) : settings.Height;
        width = Math.Clamp(width, Math.Min(900, area.Width), area.Width);
        height = Math.Clamp(height, Math.Min(600, area.Height), area.Height);
        int left = useDefault || settings.X == null ? area.X + (area.Width - width) / 2 : settings.X.Value;
        int top = useDefault || settings.Y == null ? area.Y + (area.Height - height) / 2 : settings.Y.Value;
        left = Math.Clamp(left, area.X, area.X + area.Width - width);
        top = Math.Clamp(top, area.Y, area.Y + area.Height - height);
        AppWindow.Resize(new SizeInt32(width, height)); AppWindow.Move(new PointInt32(left, top));
        settings.WindowSizingVersion = 1;
        settings.Width = width; settings.Height = height; settings.X = left; settings.Y = top;
        ws.Save();
    }
}
