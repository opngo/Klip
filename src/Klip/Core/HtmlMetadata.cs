using System.Net;
using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>What a web page says about itself in its head: title, description, cover image and icons.</summary>
public sealed partial record HtmlMetadata(string? Title, string? Description, Uri? Cover, IReadOnlyList<Uri> Icons)
{
    public static HtmlMetadata Parse(string html, Uri page)
    {
        // Icons and meta tags inside scripts, comments or inline drawings are not the page's own.
        html = Ignored().Replace(html, "");
        var root = Attribute(BaseTag().Match(html).Value, "href") is { } b && Uri.TryCreate(page, b, out var baseUri) ? baseUri : page;

        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match tag in MetaTag().Matches(html))
        {
            var name = Attribute(tag.Value, "property") ?? Attribute(tag.Value, "name") ?? Attribute(tag.Value, "itemprop");
            if (name is not null && Attribute(tag.Value, "content") is { Length: > 0 } content) meta.TryAdd(name, content);
        }
        string? First(params string[] names) => names.Select(n => Clean(meta.GetValueOrDefault(n))).FirstOrDefault(v => v is not null);

        var cover = First("og:image:secure_url", "og:image", "og:image:url", "twitter:image", "twitter:image:src", "image", "thumbnail");
        return new(
            First("og:title", "twitter:title") ?? Clean(TitleTag().Match(html).Groups[1].Value),
            First("og:description", "twitter:description", "description"),
            cover is not null && Uri.TryCreate(root, cover, out var coverUri) && coverUri.Scheme is "http" or "https" ? coverUri : null,
            FindIcons(html, root));
    }

    /// <summary>Best first. Pixel images of a useful size are safest, then touch icons, then vector and tiny ones.</summary>
    private static List<Uri> FindIcons(string html, Uri root)
    {
        var icons = new List<(int Rank, Uri Uri)>();
        foreach (Match tag in LinkTag().Matches(html))
        {
            var rel = Attribute(tag.Value, "rel")?.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
            var touch = rel.Any(r => r.StartsWith("apple-touch-icon", StringComparison.Ordinal));
            if (!touch && !rel.Contains("icon")) continue;
            if (Attribute(tag.Value, "href") is not { Length: > 0 } href || !Uri.TryCreate(root, href, out var uri)) continue;
            if (uri.Scheme is not ("http" or "https" or "data")) continue;

            var size = int.TryParse(Digits().Match(Attribute(tag.Value, "sizes") ?? "").Value, out var s) ? s : 0;
            var vector = uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || Attribute(tag.Value, "type") == "image/svg+xml";
            var rank = vector ? 3 : touch ? 2 : size is >= 32 and <= 256 ? 0 : size == 0 ? 1 : 4;
            // A second icon for dark mode is made for our dark window, but the normal one is the safer choice for both themes.
            if ((Attribute(tag.Value, "media") ?? "").Contains("dark", StringComparison.OrdinalIgnoreCase)) rank += 5;
            icons.Add((rank, uri));
        }
        return [.. icons.OrderBy(i => i.Rank).Select(i => i.Uri).Distinct()];
    }

    private static string? Attribute(string tag, string name)
    {
        var match = Regex.Match(tag, $"""[\s"'/]{name}\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+))""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        return WebUtility.HtmlDecode(match.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value).Trim();
    }

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = Spaces().Replace(WebUtility.HtmlDecode(text), " ").Trim();
        return text.Length > 300 ? text[..300] : text;
    }

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"<!--.*?-->|<script\b.*?</script>|<style\b.*?</style>|<svg\b.*?</svg>", Options | RegexOptions.Singleline)]
    private static partial Regex Ignored();

    [GeneratedRegex(@"<base\b[^>]*>", Options)]
    private static partial Regex BaseTag();

    [GeneratedRegex("""<meta\b(?:[^>"']|"[^"]*"|'[^']*')*>""", Options)]
    private static partial Regex MetaTag();

    [GeneratedRegex("""<link\b(?:[^>"']|"[^"]*"|'[^']*')*>""", Options)]
    private static partial Regex LinkTag();

    [GeneratedRegex(@"<title\b[^>]*>(.*?)</title>", Options | RegexOptions.Singleline)]
    private static partial Regex TitleTag();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
