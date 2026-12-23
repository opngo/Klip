using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>Recognizes downloaded images by their content, because servers often name them wrongly.</summary>
public static partial class ImageFile
{
    /// <returns>File extension with dot, or null when the data is not an image WinUI can show.</returns>
    public static string? Extension(ReadOnlySpan<byte> d)
    {
        if (d.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47])) return ".png";
        if (d.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ".jpg";
        if (d.StartsWith("GIF8"u8)) return ".gif";
        if (d.StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0])) return ".ico";
        if (d.Length > 12 && d.StartsWith("RIFF"u8) && d[8..].StartsWith("WEBP"u8)) return ".webp";
        if (d.Length > 12 && d[4..].StartsWith("ftypavif"u8)) return ".avif";
        var start = Encoding.UTF8.GetString(d[..Math.Min(d.Length, 1000)]).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return start.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || ((start.StartsWith("<?xml", StringComparison.Ordinal) || start.StartsWith("<!", StringComparison.Ordinal)) && start.Contains("<svg", StringComparison.OrdinalIgnoreCase))
            ? ".svg" : null;
    }

    /// <summary>
    /// Keeps only the largest picture of an .ico file. Image controls tend to pick the first, which is often 16 pixels.
    /// </summary>
    public static byte[] LargestIcon(byte[] ico)
    {
        const int header = 6, entry = 16;
        if (ico.Length < header + entry) return ico;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        var best = -1;
        var bestScore = -1L;
        for (var i = 0; i < count && header + (i + 1) * entry <= ico.Length; i++)
        {
            var e = ico.AsSpan(header + i * entry, entry);
            var width = e[0] == 0 ? 256 : e[0];
            var score = width * 1000L + BinaryPrimitives.ReadUInt16LittleEndian(e[6..]); // Size first, then color depth
            if (score > bestScore) (best, bestScore) = (i, score);
        }
        if (best < 0) return ico;
        var chosen = ico.AsSpan(header + best * entry, entry);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(chosen[8..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(chosen[12..]);
        if (length == 0 || offset + (long)length > ico.Length) return ico;
        var data = ico.AsSpan((int)offset, (int)length);
        if (Extension(data) == ".png") return data.ToArray();

        var single = new byte[header + entry + data.Length];
        single[2] = single[4] = 1;
        chosen.CopyTo(single.AsSpan(header));
        BinaryPrimitives.WriteUInt32LittleEndian(single.AsSpan(header + 12), header + entry);
        data.CopyTo(single.AsSpan(header + entry));
        return single;
    }

    /// <summary>True for drawings made only of near-black, which vanish on a dark window. GitHub's icon is one.</summary>
    public static bool IsDarkSvg(string svg)
    {
        svg = StyleBlock().Replace(svg, ""); // WinUI ignores it, and with it any dark mode variant.
        var colors = PaintColor().Matches(svg).Select(m => m.Groups[1].Value.ToLowerInvariant()).Where(c => c is not ("none" or "transparent")).ToList();
        return colors.All(c => c is "black" or "currentcolor" || (ColorValue.TryParse(c, out var v) && v.R * 0.3 + v.G * 0.59 + v.B * 0.11 < 64));
    }

    /// <summary>Whether BGRA pixels show only near-black or only near-white on a transparent background.</summary>
    public static (bool Dark, bool Light) Tone(ReadOnlySpan<byte> bgra)
    {
        int clear = 0, dark = 0, light = 0, total = bgra.Length / 4;
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) { clear++; continue; }
            var brightness = bgra[i] * 0.11 + bgra[i + 1] * 0.59 + bgra[i + 2] * 0.3;
            if (brightness < 60) dark++;
            else if (brightness > 225) light++;
        }
        var solid = total - clear;
        // An icon that fills its square brings its own background and needs no plate.
        if (solid == 0 || clear < total / 12) return (false, false);
        return (dark >= solid * 0.95, light >= solid * 0.95);
    }

    [GeneratedRegex(@"<style\b.*?</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StyleBlock();

    [GeneratedRegex("""(?:fill|stroke|stop-color)\s*[=:]\s*["']?\s*(#[0-9a-f]{3,8}|[a-z]+|rgba?\([^)]*\))""", RegexOptions.IgnoreCase)]
    private static partial Regex PaintColor();
}
