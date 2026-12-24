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

    /// <summary>Shares of the list and the preview.</summary>
    public static (double List, double Preview) Shares(ListWidth width) => width switch
    {
        ListWidth.Narrow => (36, 64),
        ListWidth.Wide => (58, 42),
        _ => (46, 54),
    };

    public static double PreviewText(TextSize size) => size switch
    {
        TextSize.Small => 12,
        TextSize.Large => 15,
        TextSize.ExtraLarge => 18,
        _ => 13,
    };

    public static RowMetrics Row(RowSize size, bool details, int lines = 1)
    {
        var (height, title, icon) = size switch
        {
            RowSize.Compact => (28d, 12d, 13d),
            RowSize.Small => (36d, 13d, 15d),
            RowSize.Medium => (44d, 14d, 16d),
            _ => (56d, 15d, 20d),
        };
        if (details) height += 14;
        var largeIcon = Math.Round(height * 1.9);
        // More lines make the row taller, but not the icon behind them: it would cover the text.
        height += (Math.Clamp(lines, 1, 3) - 1) * LineHeight(title);
        return new(height, title, icon, largeIcon);
    }

    /// <summary>Height of a line of the title, in whole pixels.</summary>
    public static double LineHeight(double titleSize) => Math.Round(titleSize * 1.36);
}
