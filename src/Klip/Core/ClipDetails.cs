using System.Globalization;

namespace Klip.Core;

public sealed record DetailRow(string Label, string Value);

/// <summary>Builds everything the UI says about an entry: title and the Information table.</summary>
public static class ClipDetails
{
    public static string Title(ClipEntry e, int lines = 1) => e.Kind switch
    {
        ClipKind.Image => $"Image ({e.Width}x{e.Height})",
        ClipKind.File when e.FilePaths is { Length: 1 } one => FileName(one[0]),
        ClipKind.File => $"{e.FilePaths.Length} files",
        _ => ContentClassifier.Title(e.Content, lines),
    };

    public static IReadOnlyList<DetailRow> Rows(ClipEntry e, string? pageTitle = null, CodeLanguage language = CodeLanguage.None)
    {
        var rows = new List<DetailRow> { new("Source", e.Source), new("Content Type", e.Kind.ToString()) };
        switch (e.Kind)
        {
            case ClipKind.Image:
                rows.Add(new("Dimensions", $"{e.Width} x {e.Height}"));
                rows.Add(new("Size", FormatBytes(e.ByteSize)));
                break;
            case ClipKind.Color when ColorValue.TryParse(e.Content, out var color):
                rows.Add(new("Hex", color.ToHex()));
                rows.Add(new("RGB", color.ToRgb()));
                rows.Add(new("HSL", color.ToHsl()));
                break;
            case ClipKind.File:
                if (e.FilePaths is [var path]) rows.Add(new("Path", path));
                else rows.Add(new("Files", e.FilePaths.Length.ToString("N0", CultureInfo.CurrentCulture)));
                if (language != CodeLanguage.None) rows.Add(new("Language", LanguageDetector.Name(language)));
                if (e.ByteSize > 0) rows.Add(new("Size", FormatBytes(e.ByteSize)));
                break;
            default:
                if (e.Kind == ClipKind.Link)
                {
                    if (pageTitle is not null) rows.Add(new("Title", pageTitle));
                    rows.Add(new("URL", e.Content.Trim()));
                }
                if (language != CodeLanguage.None) rows.Add(new("Language", LanguageDetector.Name(language)));
                rows.Add(new("Characters", e.Content.Length.ToString("N0", CultureInfo.CurrentCulture)));
                if (e.Kind != ClipKind.Link)
                {
                    rows.Add(new("Words", ContentClassifier.CountWords(e.Content).ToString("N0", CultureInfo.CurrentCulture)));
                    rows.Add(new("Lines", (e.Content.Count(c => c == '\n') + 1).ToString("N0", CultureInfo.CurrentCulture)));
                }
                break;
        }
        rows.Add(new("Copied", FormatTime(e.CopiedAt, DateTimeOffset.Now)));
        if (e.CopyCount > 1) rows.Add(new("Times Copied", e.CopyCount.ToString("N0", CultureInfo.CurrentCulture)));
        return rows;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = -1;
        do { value /= 1024; unit++; } while (value >= 1024 && unit < units.Length - 1);
        return string.Create(CultureInfo.CurrentCulture, $"{value:0.#} {units[unit]}");
    }

    public static string FormatTime(DateTimeOffset when, DateTimeOffset now)
    {
        var local = when.ToLocalTime();
        var days = (now.ToLocalTime().Date - local.Date).Days;
        var time = local.ToString("t", CultureInfo.CurrentCulture);
        return days switch
        {
            0 => $"Today, {time}",
            1 => $"Yesterday, {time}",
            _ => $"{local.ToString("d", CultureInfo.CurrentCulture)}, {time}",
        };
    }

    /// <summary>Last path segment. Handles Windows separators and roots such as "C:\".</summary>
    public static string FileName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? trimmed[(cut + 1)..] : trimmed;
    }
}
