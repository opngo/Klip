namespace Klip.Core;

/// <summary>Measurements of one list row, in effective pixels.</summary>
public sealed record RowMetrics(double Height, double TitleSize, double IconSize, double LargeIconSize);

/// <summary>Turns the size settings into numbers.</summary>
public static class Layouts
{
    /// <summary>Popup size in effective pixels. Without the preview only the list is left, so the popup gets narrower.</summary>
    public static (int Width, int Height) Popup(PopupSize size, bool preview) => (size, preview) switch
    {
        (PopupSize.Small, true) => (640, 440),
        (PopupSize.Small, false) => (340, 440),
        (PopupSize.Medium, true) => (780, 520),
        (PopupSize.Medium, false) => (400, 520),
        (_, true) => (940, 600),
        (_, false) => (460, 600),
    };

    public static RowMetrics Row(RowSize size, bool details)
    {
        var (height, title, icon) = size switch
        {
            RowSize.Compact => (28d, 12d, 13d),
            RowSize.Small => (36d, 13d, 15d),
            RowSize.Medium => (44d, 14d, 16d),
            _ => (56d, 15d, 20d),
        };
        if (details) height += 14;
        return new(height, title, icon, Math.Round(height * 1.9));
    }
}
