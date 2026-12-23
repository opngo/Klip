using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>Decides which copied links Klip may request by itself.</summary>
public static partial class LinkSafety
{
    /// <summary>True for a normal website. Intranet names and IP addresses are never contacted.</summary>
    public static bool IsPublicSite(Uri uri) =>
        uri.Scheme is "http" or "https" && PublicHost().IsMatch(uri.IdnHost) && !PrivateSuffix().IsMatch(uri.IdnHost);

    /// <summary>
    /// False for links that may do something when opened, such as one-time sign-in, password reset, or unsubscribe
    /// links. Loading their page for a preview could use them up.
    /// </summary>
    public static bool CanLoadPage(Uri uri)
    {
        if (!IsPublicSite(uri) || uri.UserInfo.Length > 0) return false;
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (ActionWord().IsMatch(path) || path.Split('/').Any(LooksRandom)) return false;
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = pair.IndexOf('=');
            var name = cut < 0 ? pair : pair[..cut];
            if (SecretName().IsMatch(name) || ActionWord().IsMatch(pair)) return false;
            if (cut >= 0 && LooksRandom(Uri.UnescapeDataString(pair[(cut + 1)..]))) return false;
        }
        return true;
    }

    /// <summary>A long run of mixed letters and digits is more likely a key than a word.</summary>
    private static bool LooksRandom(string part) =>
        LongRun().Matches(part).Any(m => m.Value.Any(char.IsAsciiDigit) && m.Value.Any(char.IsAsciiLetter));

    [GeneratedRegex(@"^(?=.{4,253}$)[a-z0-9-]+(\.[a-z0-9-]+)*\.[a-z][a-z0-9-]+$", RegexOptions.IgnoreCase)]
    private static partial Regex PublicHost();

    [GeneratedRegex(@"\.(?:local|localhost|internal|intranet|lan|home|corp|test|invalid|home\.arpa)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrivateSuffix();

    [GeneratedRegex(@"(?<![a-z])(?:reset|verify|verification|confirm|confirmation|unsubscribe|opt-?out|activate|activation|invite|invitation|magic-?link|log-?in|log-?out|sign-?in|sign-?out|sign-?up|oauth2?|sso|callback|approve|accept|decline|delete|remove|cancel|checkout|payment)(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex ActionWord();

    [GeneratedRegex(@"(?:^|[_\-.])(?:token|key|api_?key|auth|sig|signature|secret|code|password|pwd|pass|otp|session|sid|ticket|jwt|nonce|state|credential|access)(?:$|[_\-.])|token$|key$|signature$", RegexOptions.IgnoreCase)]
    private static partial Regex SecretName();

    [GeneratedRegex(@"[A-Za-z0-9+/=]{32,}")]
    private static partial Regex LongRun();
}
