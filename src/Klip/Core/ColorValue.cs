using System.Globalization;
using System.Text.RegularExpressions;

namespace Klip.Core;

/// <summary>Parses CSS-style colors: #rgb, #rgba, #rrggbb, #rrggbbaa, rgb(), rgba(), hsl(), hsla().</summary>
public readonly partial record struct ColorValue(byte R, byte G, byte B, byte A)
{
    [GeneratedRegex(@"^#([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$", RegexOptions.IgnoreCase)]
    private static partial Regex HexPattern();

    [GeneratedRegex(@"^(rgb|hsl)a?\(\s*([\d.]+)(?:deg)?\s*[, ]\s*([\d.]+)(%?)\s*[, ]\s*([\d.]+)(%?)\s*(?:[,/]\s*([\d.]+)(%?)\s*)?\)$", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionPattern();

    public static bool TryParse(string text, out ColorValue color)
    {
        color = default;
        text = text.Trim();
        if (text.Length is < 4 or > 64) return false;

        var hex = HexPattern().Match(text);
        if (hex.Success)
        {
            var digits = hex.Groups[1].Value;
            if (digits.Length <= 4) digits = string.Concat(digits.Select(c => new string(c, 2)));
            if (digits.Length == 6) digits += "FF";
            var value = uint.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            color = new ColorValue((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }

        var fn = FunctionPattern().Match(text);
        if (!fn.Success) return false;

        if (!Number(fn.Groups[2].Value, out var a) || !Number(fn.Groups[3].Value, out var b) || !Number(fn.Groups[5].Value, out var c))
            return false;

        var alpha = 1d;
        if (fn.Groups[7].Success)
        {
            if (!Number(fn.Groups[7].Value, out alpha)) return false;
            if (fn.Groups[8].Value == "%") alpha /= 100;
        }
        var alphaByte = ToByte(alpha * 255);

        if (fn.Groups[1].Value.Equals("rgb", StringComparison.OrdinalIgnoreCase))
        {
            // Percentages are not valid for only some channels, and values above 255 are not colors.
            if (fn.Groups[4].Value.Length > 0 || fn.Groups[6].Value.Length > 0 || a > 255 || b > 255 || c > 255) return false;
            color = new ColorValue(ToByte(a), ToByte(b), ToByte(c), alphaByte);
            return true;
        }

        if (a > 360 || b > 100 || c > 100) return false;
        var (r, g, bl) = FromHsl(a, b / 100, c / 100);
        color = new ColorValue(r, g, bl, alphaByte);
        return true;
    }

    public string ToHex() => A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}{A:X2}";

    public string ToRgb() => A == 255
        ? $"rgb({R}, {G}, {B})"
        : string.Create(CultureInfo.InvariantCulture, $"rgba({R}, {G}, {B}, {A / 255d:0.##})");

    public string ToHsl()
    {
        double r = R / 255d, g = G / 255d, b = B / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        double l = (max + min) / 2, h = 0, s = 0;
        if (delta > 0)
        {
            s = delta / (1 - Math.Abs(2 * l - 1));
            h = max == r ? ((g - b) / delta % 6) : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
            h = (h * 60 + 360) % 360;
        }
        return $"hsl({Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)";
    }

    private static (byte, byte, byte) FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = ((int)(h / 60) % 6) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return (ToByte((r + m) * 255), ToByte((g + m) * 255), ToByte((b + m) * 255));
    }

    private static bool Number(string s, out double value) =>
        double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}
