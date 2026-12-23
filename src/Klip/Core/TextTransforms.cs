using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Klip.Core;

public sealed record TextTransform(string Name, Func<string> Apply);

/// <summary>Other forms an entry can be pasted in.</summary>
public static partial class TextTransforms
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Compact = new() { Encoder = Indented.Encoder };

    /// <param name="pageTitle">Title of the website when the entry is a link and it is known.</param>
    public static List<TextTransform> For(ClipEntry entry, string? pageTitle = null)
    {
        var text = entry.Content;
        var list = new List<TextTransform>();
        switch (entry.Kind)
        {
            case ClipKind.Color when ColorValue.TryParse(text, out var color):
                list.Add(new("HEX", color.ToHex));
                list.Add(new("RGB", color.ToRgb));
                list.Add(new("HSL", color.ToHsl));
                break;
            case ClipKind.Link when ContentClassifier.TryGetLink(text, out var uri):
                list.Add(new("Markdown link", () => $"[{(pageTitle ?? uri.Host).Replace("[", "\\[").Replace("]", "\\]")}]({text.Trim()})"));
                if (WithoutTracking(text) is var clean && clean != text.Trim()) list.Add(new("Link without tracking", () => clean));
                if (uri.Host.Length > 0) list.Add(new("Website name only", () => uri.Host));
                break;
            case ClipKind.File:
                list.Add(new("Path as text", () => string.Join(Environment.NewLine, entry.FilePaths)));
                list.Add(new("File name as text", () => string.Join(Environment.NewLine, entry.FilePaths.Select(ClipDetails.FileName))));
                break;
            case ClipKind.Text or ClipKind.Code:
                if (ContentClassifier.IsJson(text.Trim()))
                {
                    list.Add(new("Formatted JSON", () => Json(text, Indented)));
                    list.Add(new("Compact JSON", () => Json(text, Compact)));
                }
                if (text != text.Trim()) list.Add(new("Without spaces around it", text.Trim));
                if (text.Trim().Contains('\n')) list.Add(new("One line", () => Spaces().Replace(text.Trim(), " ")));
                list.Add(new("UPPERCASE", () => text.ToUpper(CultureInfo.CurrentCulture)));
                list.Add(new("lowercase", () => text.ToLower(CultureInfo.CurrentCulture)));
                if (entry.Kind == ClipKind.Text) list.Add(new("Title Case", () => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLower(CultureInfo.CurrentCulture))));
                break;
        }
        return list;
    }

    /// <summary>Removes the parameters that only tell a website where a visitor came from.</summary>
    public static string WithoutTracking(string link)
    {
        link = link.Trim();
        var query = link.IndexOf('?');
        if (query < 0) return link;
        var hash = link.IndexOf('#', query);
        var end = hash < 0 ? link.Length : hash;
        var kept = link[(query + 1)..end].Split('&').Where(p => !Tracking().IsMatch(p)).ToArray();
        return link[..query] + (kept.Length > 0 ? "?" + string.Join('&', kept) : "") + link[end..];
    }

    private static string Json(string text, JsonSerializerOptions options)
    {
        using var document = JsonDocument.Parse(text);
        return JsonSerializer.Serialize(document.RootElement, options);
    }

    [GeneratedRegex(@"^(?:utm_\w+|fbclid|gclid|dclid|gbraid|wbraid|msclkid|mc_[ce]id|igshid|igsh|yclid|twclid|ttclid|_hsenc|_hsmi|si|ref_src|ref_url|spm)(?:=|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Tracking();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
