namespace Klip.Core;

/// <summary>A ready-made set of appearance settings.</summary>
public sealed record Look(string Name, Action<AppSettings> Change);

/// <summary>Looks to start from. Each one resets the appearance first, so the result never depends on what was set before.</summary>
public static class Looks
{
    public static readonly Look[] All =
    [
        new("Standard", _ => { }),
        new("Midnight", s =>
        {
            s.Backdrop = BackdropStyle.AcrylicDark;
            s.WindowBorder = WindowBorder.None;
            s.RowLines = false;
        }),
        new("Heat", s =>
        {
            s.Backdrop = BackdropStyle.AcrylicDark;
            (s.BackdropTint, s.EffectColor, s.CustomEffect) = (BackdropTint.Violet, EffectColor.Custom, "#FF6A3D");
            (s.Tint, s.EffectWhen, s.RowLines) = (TintStrength.Strong, EffectWhen.HoverAndSelected, false);
        }),
        new("Glass", s => (s.Backdrop, s.SeeThrough, s.RowLines) = (BackdropStyle.AcrylicThin, SeeThrough.Most, false)),
        new("Mica", s => (s.Backdrop, s.EffectColor, s.WindowBorder) = (BackdropStyle.Mica, EffectColor.Accent, WindowBorder.Accent)),
        new("Colorful", s =>
        {
            (s.BackdropTint, s.ColorIcons) = (BackdropTint.Accent, true);
            (s.EffectWhen, s.Tint) = (EffectWhen.Always, TintStrength.Subtle);
        }),
        new("Plain", s =>
        {
            (s.Backdrop, s.WindowCorners) = (BackdropStyle.Solid, WindowCorners.Small);
            (s.Effect, s.RowIcons, s.BoldTitles) = (RowEffect.None, RowIcons.Types, false);
        }),
    ];

    /// <summary>Leaves the size and place of the window, the preview and everything that is not about looks alone.</summary>
    public static void Apply(Look look, AppSettings s)
    {
        var fresh = new AppSettings();
        (s.Backdrop, s.SeeThrough, s.Theme) = (fresh.Backdrop, fresh.SeeThrough, fresh.Theme);
        (s.BackdropTint, s.WindowCorners, s.WindowBorder) = (fresh.BackdropTint, fresh.WindowCorners, fresh.WindowBorder);
        (s.RowIcons, s.ColorIcons, s.BoldTitles, s.RowLines) = (fresh.RowIcons, fresh.ColorIcons, fresh.BoldTitles, fresh.RowLines);
        (s.Effect, s.EffectWhen, s.EffectColor) = (fresh.Effect, fresh.EffectWhen, fresh.EffectColor);
        (s.GradientShape, s.Tint, s.EffectSpeed) = (fresh.GradientShape, fresh.Tint, fresh.EffectSpeed);
        look.Change(s);
    }
}
