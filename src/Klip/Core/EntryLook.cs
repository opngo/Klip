namespace Klip.Core;

/// <summary>Icon (Segoe Fluent Icons) and base color (0xRRGGBB) of a list row.</summary>
public readonly record struct EntryLook(string Glyph, uint Rgb)
{
    private static readonly EntryLook Text = new("\uE8D2", 0x71809A);
    private static readonly EntryLook Code = new("\uE943", 0x8E63D6);
    private static readonly EntryLook Link = new("\uE71B", 0x1F9E94);
    private static readonly EntryLook Image = new("\uE8B9", 0x5A94BD);
    private static readonly EntryLook Files = new("\uE8C8", 0xC98A2B);
    private static readonly EntryLook OtherFile = new("\uE7C3", 0x8A8073);
    private static readonly EntryLook Folder = new("\uE8B7", 0xD9A520);

    // What the user recognizes a file by. Unknown extensions get the plain page icon.
    private static readonly (EntryLook Look, string[] Extensions)[] FileTypes =
    [
        (Image, ["png", "jpg", "jpeg", "gif", "bmp", "webp", "svg", "ico", "heic", "avif", "tif", "tiff", "psd"]),
        (new("\uEA90", 0xD1453B), ["pdf"]),
        (new("\uE8A5", 0x3F7FE0), ["doc", "docx", "odt", "rtf", "txt", "md", "epub"]),
        (new("\uE9D2", 0x2E9E5B), ["xls", "xlsx", "ods", "csv", "tsv"]),
        (new("\uE786", 0xDB6B2F), ["ppt", "pptx", "odp", "key"]),
        (new("\uF012", 0xA9744F), ["zip", "rar", "7z", "tar", "gz", "xz", "bz2", "iso", "cab"]),
        (new("\uEC4F", 0xD4569E), ["mp3", "wav", "flac", "ogg", "m4a", "aac", "opus", "wma"]),
        (new("\uE714", 0xB8406E), ["mp4", "mkv", "mov", "avi", "webm", "wmv", "m4v"]),
        (new("\uECAA", 0x5C6BC0), ["exe", "msi", "msix", "appx", "dll", "lnk"]),
        (Code, ["cs", "xaml", "js", "ts", "jsx", "tsx", "py", "java", "kt", "c", "h", "cpp", "hpp", "rs", "go", "rb", "php", "swift",
            "html", "css", "scss", "json", "xml", "yaml", "yml", "toml", "sql", "sh", "ps1", "bat", "cmd", "lua", "csproj", "sln", "slnx"]),
        (new("\uE8E9", 0x4F9AA8), ["ttf", "otf", "woff", "woff2"]),
    ];

    private static readonly Dictionary<string, EntryLook> ByExtension =
        FileTypes.SelectMany(t => t.Extensions, (t, e) => (e, t.Look)).ToDictionary(p => p.e, p => p.Look, StringComparer.OrdinalIgnoreCase);

    public static EntryLook For(ClipEntry entry) => entry.Kind switch
    {
        ClipKind.Code => Code,
        ClipKind.Link => Link,
        ClipKind.Image => Image,
        ClipKind.Color => new("\uE790", ColorValue.TryParse(entry.Content, out var c) ? (uint)(c.R << 16 | c.G << 8 | c.B) : 0x808080),
        ClipKind.File => ForFiles(entry.FilePaths),
        _ => Text,
    };

    /// <summary>Color of the gradient. Very bright colors are toned down on dark, where the title is white.</summary>
    public static uint GradientColor(uint own, uint accent, EffectColor choice, bool dark, uint custom = 0)
    {
        var rgb = choice switch { EffectColor.Accent => accent, EffectColor.Gray => 0x7D8590u, EffectColor.Custom => custom, _ => own };
        var (r, g, b) = (rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        const double brightest = 150;
        var luma = 0.299 * r + 0.587 * g + 0.114 * b;
        if (!dark || luma <= brightest) return rgb;
        var share = brightest / luma;
        return (uint)(r * share) << 16 | (uint)(g * share) << 8 | (uint)(b * share);
    }

    /// <summary>Icon for a kind, used by the filter list.</summary>
    public static string GlyphFor(ClipKind? kind) => kind switch
    {
        null => "\uE8FD",
        ClipKind.File => Files.Glyph,
        ClipKind.Color => "\uE790",
        _ => For(new ClipEntry { Kind = kind.Value }).Glyph,
    };

    private static EntryLook ForFiles(string[] paths)
    {
        if (paths.Length != 1) return Files;
        var name = ClipDetails.FileName(paths[0]);
        var dot = name.LastIndexOf('.');
        if (dot < 0) return Folder; // Almost always a folder. Checking the disk could hang on a network path.
        return ByExtension.TryGetValue(name[(dot + 1)..], out var look) ? look : OtherFile;
    }
}
