using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Klip.Core;

namespace Klip.Services;

/// <summary>Title and cover of a web page. The cover is a local file.</summary>
public sealed record SitePage(string? Title, string? Description, string? CoverFile);

/// <summary>
/// Gets icons, titles and cover images from the copied websites themselves and caches them. Only when
/// <see cref="UseIconService"/> is on, DuckDuckGo is asked for icons a website refuses to give. Icons are asked for with the host name only. A page is loaded only for links <see cref="LinkSafety"/> allows.
/// </summary>
internal sealed class WebsiteService(string folder) : IDisposable
{
    private const int MaxHtml = 1_500_000, MaxIcon = 1_000_000, MaxCover = 8_000_000, MaxRedirects = 6;
    private static readonly TimeSpan RetryIcon = TimeSpan.FromDays(3), RefreshPage = TimeSpan.FromDays(14);

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false, // Followed by hand, so a website cannot send Klip into the local network.
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
    })
    {
        Timeout = TimeSpan.FromSeconds(12),
        DefaultRequestVersion = HttpVersion.Version20,
        DefaultRequestHeaders =
        {
            // Many sites send an error page to clients that do not look like a browser.
            { "User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36" },
            { "Accept-Language", "en-US,en;q=0.8" },
        },
    };

    private readonly SemaphoreSlim _slots = new(6);
    private readonly Requests<string> _icons = new();
    private readonly Requests<SitePage> _pages = new();

    /// <summary>Asks DuckDuckGo for missing icons, which tells it the host name.</summary>
    public bool UseIconService
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            _icons.ForgetFailed(TimeSpan.Zero);
        }
    }

    /// <summary>Local icon file for the link's website, or null. Call from the UI thread.</summary>
    public Task<string?> GetIconAsync(Uri uri)
    {
        if (!LinkSafety.IsPublicSite(uri)) return Task.FromResult<string?>(null);
        var host = uri.IdnHost.ToLowerInvariant();
        return _icons.Get(host, () => Guarded(() => LoadIconAsync(host)));
    }

    /// <summary>Title and cover of the page, or null. Call from the UI thread.</summary>
    public Task<SitePage?> GetPageAsync(Uri uri)
    {
        if (!LinkSafety.CanLoadPage(uri)) return Task.FromResult<SitePage?>(null);
        var key = uri.GetLeftPart(UriPartial.Query);
        return _pages.Get(key, () => Guarded(() => LoadPageAsync(new Uri(key))));
    }

    private async Task<T?> Guarded<T>(Func<Task<T?>> load) where T : class
    {
        try
        {
            Directory.CreateDirectory(folder);
            await _slots.WaitAsync().ConfigureAwait(false);
            try { return await load().ConfigureAwait(false); }
            finally { _slots.Release(); }
        }
        catch (Exception ex) when (IsExpected(ex)) { return null; } // Offline or refused. Tried again later.
    }

    /// <summary>Remembers running and finished requests, so each is made once. Failed ones may be repeated after some minutes.</summary>
    private sealed class Requests<T> where T : class
    {
        private readonly Dictionary<string, (Task<T?> Task, DateTime Started)> _known = [];

        public Task<T?> Get(string key, Func<Task<T?>> load)
        {
            ForgetFailed(TimeSpan.FromMinutes(5));
            if (!_known.TryGetValue(key, out var request)) _known[key] = request = (Task.Run(load), DateTime.UtcNow);
            return request.Task;
        }

        public void ForgetFailed(TimeSpan after)
        {
            foreach (var (key, (task, started)) in _known)
                if (task.IsCompleted && (task.IsFaulted || task.Result is null) && DateTime.UtcNow - started >= after) _known.Remove(key);
        }

        public void Clear() => _known.Clear();
    }

    private static bool IsExpected(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ObjectDisposedException;

    // ---- Icons ----

    private async Task<string?> LoadIconAsync(string host)
    {
        var known = Directory.EnumerateFiles(folder, host + ".icon.*").FirstOrDefault();
        if (known is not null)
        {
            if (!known.EndsWith(".none", StringComparison.Ordinal)) return known;
            if (!UseIconService && DateTime.UtcNow - File.GetLastWriteTimeUtc(known) < RetryIcon) return null;
            File.Delete(known);
        }

        var reached = false;
        // docs.example.com often has no icon of its own, while example.com does.
        for (var site = host; site.Contains('.'); site = site[(site.IndexOf('.') + 1)..])
        {
            var root = new Uri($"https://{site}/");
            var candidates = new List<Uri>();
            if (await TryGetAsync(root, "text/html,application/xhtml+xml", MaxHtml) is var (html, address, _))
            {
                reached = true;
                candidates.AddRange(HtmlMetadata.Parse(Decode(html, null), address).Icons.Take(6));
                candidates.Add(new Uri(address, "/favicon.ico"));
            }
            candidates.Add(new Uri(root, "/favicon.ico"));
            candidates.Add(new Uri(root, "/apple-touch-icon.png"));
            foreach (var candidate in candidates.Distinct())
                if (await SaveIconAsync(host, candidate) is { } file) return file;
        }
        if (UseIconService && await SaveIconAsync(host, new Uri($"https://icons.duckduckgo.com/ip3/{host}.ico")) is { } other) return other;
        if (reached) await WriteAsync(Path.Combine(folder, host + ".icon.none"), []).ConfigureAwait(false);
        return null;
    }

    private async Task<string?> SaveIconAsync(string host, Uri address)
    {
        if (await DownloadImageAsync(address, MaxIcon) is not { } image) return null;
        var data = image.Extension == ".ico" ? ImageFile.LargestIcon(image.Data) : image.Data;
        var file = Path.Combine(folder, host + ".icon" + ImageFile.Extension(data));
        await WriteAsync(file, data).ConfigureAwait(false);
        return file;
    }

    // ---- Pages ----

    private sealed record CachedPage(string? Title, string? Description, string? Cover);

    private async Task<SitePage?> LoadPageAsync(Uri uri)
    {
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)))[..32];
        var info = Path.Combine(folder, name + ".page.json");
        if (File.Exists(info) && DateTime.UtcNow - File.GetLastWriteTimeUtc(info) < RefreshPage
            && JsonSerializer.Deserialize<CachedPage>(await File.ReadAllBytesAsync(info).ConfigureAwait(false)) is { } cached)
            return new(cached.Title, cached.Description, cached.Cover is { } c && File.Exists(Path.Combine(folder, c)) ? Path.Combine(folder, c) : null);

        if (await DownloadImageAsync(uri, MaxCover, onlyByName: true) is { } direct) // The link is an image itself.
        {
            var file = Path.Combine(folder, name + ".cover" + direct.Extension);
            await WriteAsync(file, direct.Data).ConfigureAwait(false);
            return await SaveAsync(new(Path.GetFileName(uri.AbsolutePath), null, Path.GetFileName(file)));
        }

        var known = KnownSites.For(uri);
        HtmlMetadata? page = null;
        if (known?.Info is { } infoUri)
        {
            if (await TryGetAsync(infoUri, "application/json", MaxIcon) is var (json, _, _))
            {
                using var document = JsonDocument.Parse(json);
                page = new(document.RootElement.TryGetProperty("title", out var title) ? title.GetString() : null, null,
                    document.RootElement.TryGetProperty("thumbnail_url", out var picture) && Uri.TryCreate(picture.GetString(), UriKind.Absolute, out var address) ? address : null, []);
            }
        }
        else if (await TryGetAsync(uri, "text/html,application/xhtml+xml", MaxHtml) is var (html, address, charset) && !KnownSites.IsSignIn(uri, address))
            page = HtmlMetadata.Parse(Decode(html, charset), address);
        if (page is null && known is null) return null;

        string? cover = null;
        Uri?[] ofPage = [page?.Cover], ofSite = known?.Covers ?? [];
        var covers = known?.Info is null ? ofPage.Concat(ofSite) : ofSite.Concat(ofPage); // oEmbed pictures are small.
        foreach (var coverUri in covers.OfType<Uri>())
        {
            if (await DownloadImageAsync(coverUri, MaxCover) is not { Data.Length: > 200 } image) continue; // Smaller is a tracking pixel or a placeholder.
            cover = name + ".cover" + image.Extension;
            await WriteAsync(Path.Combine(folder, cover), image.Data).ConfigureAwait(false);
            break;
        }
        return await SaveAsync(new(page?.Title, page?.Description, cover));

        async Task<SitePage?> SaveAsync(CachedPage result)
        {
            if (result is { Title: null, Cover: null }) return null;
            await WriteAsync(info, JsonSerializer.SerializeToUtf8Bytes(result)).ConfigureAwait(false);
            return new(result.Title, result.Description, result.Cover is null ? null : Path.Combine(folder, result.Cover));
        }
    }

    /// <summary>Removes covers and titles that were not refreshed for a while.</summary>
    public void RemoveOldPages()
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
                if ((file.Contains(".page.", StringComparison.Ordinal) || file.Contains(".cover.", StringComparison.Ordinal))
                    && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > RefreshPage * 2) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Forgets every title and cover, and with <paramref name="icons"/> the icons as well.</summary>
    public void Clear(bool icons)
    {
        _pages.Clear();
        if (icons) _icons.Clear();
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
                if (icons || file.Contains(".page.", StringComparison.Ordinal) || file.Contains(".cover.", StringComparison.Ordinal)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ---- Requests ----

    private async Task<(byte[] Data, string Extension)?> DownloadImageAsync(Uri uri, int limit, bool onlyByName = false)
    {
        if (onlyByName && Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".svg" or ".avif")) return null;
        byte[] data;
        if (uri.Scheme == "data")
        {
            var cut = uri.OriginalString.IndexOf(',');
            if (cut < 0) return null;
            var body = Uri.UnescapeDataString(uri.OriginalString[(cut + 1)..]);
            if (uri.OriginalString.AsSpan(0, cut).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            {
                try { data = Convert.FromBase64String(body); }
                catch (FormatException) { return null; }
            }
            else data = Encoding.UTF8.GetBytes(body);
        }
        else
        {
            if (await TryGetAsync(uri, "image/png,image/jpeg,image/webp,image/svg+xml,image/*;q=0.8", limit) is not var (bytes, _, _)) return null;
            data = bytes;
        }
        return ImageFile.Extension(data) is { } extension ? (data, extension) : null;
    }

    /// <returns>Null when the server is unreachable or answers with an error. Longer answers are cut off for pages and refused for images.</returns>
    private async Task<(byte[] Data, Uri Address, string? Charset)?> TryGetAsync(Uri uri, string accept, int limit)
    {
        try
        {
            for (var i = 0; i < MaxRedirects; i++)
            {
                if (!LinkSafety.IsPublicSite(uri)) return null;
                using var request = new HttpRequestMessage(HttpMethod.Get, uri) { Headers = { { "Accept", accept } } };
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    uri = new Uri(uri, location);
                    continue;
                }
                if (!response.IsSuccessStatusCode) return null;

                var isPage = limit == MaxHtml;
                if (isPage && response.Content.Headers.ContentType?.MediaType is { } type && !type.Contains("html", StringComparison.OrdinalIgnoreCase)) return null;
                if (!isPage && response.Content.Headers.ContentLength > limit) return null;
                using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var data = new MemoryStream();
                using var timeout = new CancellationTokenSource(_http.Timeout);
                var buffer = new byte[32 * 1024];
                int read;
                while ((read = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    data.Write(buffer, 0, read);
                    if (data.Length <= limit) continue;
                    if (!isPage) return null;
                    break;
                }
                return (data.ToArray(), uri, response.Content.Headers.ContentType?.CharSet);
            }
            return null;
        }
        catch (Exception ex) when (IsExpected(ex)) { return null; }
    }

    private static string Decode(byte[] html, string? charset)
    {
        if (charset is null)
        {
            var start = Encoding.ASCII.GetString(html, 0, Math.Min(html.Length, 2048));
            var at = start.IndexOf("charset=", StringComparison.OrdinalIgnoreCase);
            if (at >= 0) charset = new string([.. start[(at + 8)..].TrimStart('"', '\'').TakeWhile(c => char.IsLetterOrDigit(c) || c is '-' or '_')]);
        }
        try { return Encoding.GetEncoding(charset?.Trim('"', '\'', ' ') ?? "utf-8").GetString(html); }
        catch (ArgumentException) { return Encoding.UTF8.GetString(html); }
    }

    /// <summary>Writes under another name first, so a crash never leaves half an image behind.</summary>
    private static async Task WriteAsync(string file, byte[] data)
    {
        var temp = file + "." + Path.GetRandomFileName();
        await File.WriteAllBytesAsync(temp, data).ConfigureAwait(false);
        File.Move(temp, file, overwrite: true);
    }

    public void Dispose() => _http.Dispose();
}
