namespace Klip.Core;

/// <summary>How acrylic or Mica is mixed: a color over the blurred picture, after its brightness was pulled toward that color.</summary>
/// <param name="Tint">The color, as RGB.</param>
/// <param name="TintOpacity">How much of the color is laid on top.</param>
/// <param name="Luminosity">How far the brightness behind is replaced by that of the color.</param>
public sealed record BackdropMix(uint Tint, double TintOpacity, double Luminosity);

/// <summary>Decides the colors of the window background. Text stays readable on every result, whatever is behind the window.</summary>
public static class BackdropColors
{
    private const uint Night = 0x0A0A0A, Dark = 0x202020, Light = 0xF3F3F3, White = 0xFFFFFF;

    /// <param name="style">The background in use. On Windows 10 that is not the chosen one when that is Mica.</param>
    /// <returns>Null when the colors Windows has built in should be used.</returns>
    public static BackdropMix? For(BackdropStyle style, AppSettings settings, uint accent, bool dark)
    {
        var level = (int)settings.SeeThrough;
        var tint = ColorOf(settings.BackdropTint, settings.CustomTint, accent);
        if (tint is null && level == 0 && style is not (BackdropStyle.AcrylicDark or BackdropStyle.AcrylicLight or BackdropStyle.MicaDark)) return null;

        // Each list goes from standard to most see-through.
        (double, double)[] mixes = style switch
        {
            BackdropStyle.AcrylicDark => [(0.60, 0.92), (0.45, 0.84), (0.30, 0.74)],
            BackdropStyle.AcrylicLight => [(0.60, 0.92), (0.45, 0.84), (0.30, 0.74)],
            BackdropStyle.AcrylicThin => [(0.25, 0.80), (0.20, 0.70), (0.15, 0.64)],
            BackdropStyle.Mica => [(0.80, 1.00), (0.50, 0.85), (0.25, 0.72)],
            BackdropStyle.MicaAlt => [(0.35, 0.98), (0.20, 0.82), (0.08, 0.68)],
            BackdropStyle.MicaDark => [(0.55, 0.94), (0.35, 0.86), (0.18, 0.76)],
            _ => [(0.50, 0.92), (0.30, 0.80), (0.20, 0.70)],
        };
        var (opacity, luminosity) = mixes[Math.Clamp(level, 0, mixes.Length - 1)];
        var color = Solid(style, settings, accent, dark);
        if (tint is not null) opacity = Math.Max(opacity, 0.45); // Below that the picture behind drowns the color.
        return new(color, opacity, luminosity);
    }

    /// <summary>The same color without anything shining through, for solid windows and for when Windows turns effects off.</summary>
    public static uint Solid(BackdropStyle style, AppSettings settings, uint accent, bool dark)
    {
        var night = style is BackdropStyle.AcrylicDark or BackdropStyle.MicaDark or BackdropStyle.MicaAlt;
        var neutral = dark ? night ? Night : Dark : style == BackdropStyle.AcrylicLight ? White : Light;
        if (ColorOf(settings.BackdropTint, settings.CustomTint, accent) is not { } tint) return neutral;
        if (!dark) return Mix(neutral, tint, 0.22);
        // A bright color is darkened first, so yellow does not end up lighter than blue.
        var brightest = Math.Max(tint >> 16 & 255, Math.Max(tint >> 8 & 255, tint & 255));
        var deep = brightest == 0 ? 0 : Scale(tint, Math.Min(1, 110d / brightest));
        return Mix(neutral, deep, night ? 0.42 : 0.55);
    }

    /// <summary>What a color choice stands for. Null means no color.</summary>
    public static uint? ColorOf(BackdropTint choice, string custom, uint accent) => choice switch
    {
        BackdropTint.None => null,
        BackdropTint.Accent => accent,
        BackdropTint.Blue => 0x2F6FED,
        BackdropTint.Violet => 0x7A4DE8,
        BackdropTint.Pink => 0xD6409F,
        BackdropTint.Red => 0xE5484D,
        BackdropTint.Orange => 0xF07B2A,
        BackdropTint.Green => 0x2E9E5B,
        BackdropTint.Teal => 0x12908E,
        _ => Parse(custom),
    };

    /// <summary>Reads a color written as #RRGGBB. Anything else gives violet.</summary>
    public static uint Parse(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var rgb) ? rgb : 0x5B3DF5;

    public static string Format(uint rgb) => $"#{rgb & 0xFFFFFF:X6}";

    /// <summary>Roughly what the window looks like over one plain color.</summary>
    public static uint Over(BackdropMix mix, uint behind)
    {
        var target = Luma(mix.Tint);
        var scene = Luma(behind);
        var shift = (target - scene) * mix.Luminosity;
        uint Channel(int at) => (uint)Math.Clamp((behind >> at & 255) + shift, 0, 255) << at;
        return Mix(Channel(16) | Channel(8) | Channel(0), mix.Tint, mix.TintOpacity);
    }

    /// <summary>Contrast between two colors by the rules of WCAG, from 1 to 21.</summary>
    public static double Contrast(uint a, uint b)
    {
        var (x, y) = (Brightness(a), Brightness(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);

        static double Brightness(uint rgb) => 0.2126 * Linear(rgb >> 16 & 255) + 0.7152 * Linear(rgb >> 8 & 255) + 0.0722 * Linear(rgb & 255);
        static double Linear(uint value) => value / 255d is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double Luma(uint rgb) => 0.299 * (rgb >> 16 & 255) + 0.587 * (rgb >> 8 & 255) + 0.114 * (rgb & 255);

    private static uint Scale(uint rgb, double by) => Mix(0, rgb, by);

    private static uint Mix(uint from, uint to, double share)
    {
        uint Channel(int at) => (uint)Math.Round((from >> at & 255) + ((double)(to >> at & 255) - (from >> at & 255)) * share) << at;
        return Channel(16) | Channel(8) | Channel(0);
    }
}
