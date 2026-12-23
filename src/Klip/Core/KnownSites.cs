using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>Sites whose own preview service works better than reading the page.</summary>
public static partial class KnownSites
{
    /// <param name="Info">oEmbed address that answers with title and picture as JSON, or null to read the page.</param>
    /// <param name="Covers">Images to try, best first.</param>
    public sealed record Preview(Uri? Info, Uri[] Covers);

    public static Preview? For(Uri uri)
    {
        var host = uri.IdnHost.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (host is "youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtu.be" && VideoId().Match(uri.PathAndQuery) is { Success: true } video)
        {
            var id = video.Groups[1].Value;
            var page = Uri.EscapeDataString("https://www.youtube.com/watch?v=" + id);
            return new(new($"https://www.youtube.com/oembed?format=json&url={page}"),
                [new($"https://i.ytimg.com/vi/{id}/maxresdefault.jpg"), new($"https://i.ytimg.com/vi/{id}/mqdefault.jpg")]);
        }
        if (host == "open.spotify.com" && uri.AbsolutePath.Length > 1)
            return new(new($"https://open.spotify.com/oembed?url={Uri.EscapeDataString(uri.GetLeftPart(UriPartial.Path))}"), []);
        if (host == "github.com" && Repository().Match(uri.AbsolutePath) is { Success: true } repo)
            return new(null, [new($"https://opengraph.githubassets.com/1/{repo.Groups[1].Value}")]);
        return null;
    }

    [GeneratedRegex(@"(?:[?&]v=|^/(?:shorts/|embed/|live/)?)([A-Za-z0-9_-]{11})(?:$|[?&/])")]
    private static partial Regex VideoId();

    /// <summary>True when a link ended at a sign-in page, whose title says nothing about the link.</summary>
    public static bool IsSignIn(Uri link, Uri reached) => link.AbsolutePath != reached.AbsolutePath && SignIn().IsMatch(reached.AbsolutePath) && !SignIn().IsMatch(link.AbsolutePath);

    [GeneratedRegex(@"/(?:[\w.-]*(?:sign-?in|log-?in|login|oauth2?|authorize|sso))(?:/|$|\.)", RegexOptions.IgnoreCase)]
    private static partial Regex SignIn();

    [GeneratedRegex(@"^/([\w.-]+/[\w.-]+)(?:/|$)")]
    private static partial Regex Repository();
}
