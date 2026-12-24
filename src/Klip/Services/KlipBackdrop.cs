using Klip.Core;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Klip.Services;

/// <summary>
/// Acrylic or Mica behind the popup. The ready-made WinUI classes offer no thin or see-through
/// acrylic, and turn plain gray whenever the window is not active, which flashes each time Klip opens.
/// </summary>
internal sealed partial class KlipBackdrop : SystemBackdrop
{
    private readonly BackdropStyle _style;
    private BackdropMix? _mix;
    private uint _solid;
    private bool _dark;
    private readonly SystemBackdropConfiguration _configuration = new() { IsInputActive = true };
    private ISystemBackdropControllerWithTargets? _controller;

    private KlipBackdrop(BackdropStyle style) => _style = style;

    /// <returns>Null when the background should be solid, by choice or because Windows lacks the effect.</returns>
    public static KlipBackdrop? Create(AppSettings settings, uint accent, bool dark)
    {
        var style = Usable(settings.Backdrop);
        if (style == BackdropStyle.Solid) return null;
        var backdrop = new KlipBackdrop(style);
        backdrop.Mix(settings, accent, dark);
        return backdrop;
    }

    /// <summary>Changes colors and transparency of a background in use. False when it has to be replaced.</summary>
    public bool TryChange(AppSettings settings, uint accent, bool dark)
    {
        var before = _mix;
        if (Usable(settings.Backdrop) != _style) return false;
        Mix(settings, accent, dark);
        if (before is not null && _mix is null) return false; // The built-in colors only come back with a new controller.
        _configuration.Theme = Theme;
        if (_controller is not null) Paint(_controller);
        return true;
    }

    private static BackdropStyle Usable(BackdropStyle style)
    {
        if (IsMica(style) && !MicaController.IsSupported()) style = style == BackdropStyle.MicaDark ? BackdropStyle.AcrylicDark : BackdropStyle.Acrylic; // Windows 10
        return IsMica(style) || DesktopAcrylicController.IsSupported() ? style : BackdropStyle.Solid;
    }

    private static bool IsMica(BackdropStyle style) => style is BackdropStyle.Mica or BackdropStyle.MicaAlt or BackdropStyle.MicaDark;

    private void Mix(AppSettings settings, uint accent, bool dark)
    {
        _dark = dark;
        _mix = BackdropColors.For(_style, settings, accent, dark);
        _solid = BackdropColors.Solid(_style, settings, accent, dark);
    }

    private SystemBackdropTheme Theme => _dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        UpdateConfiguration(connectedTarget, xamlRoot);
        _controller = CreateController();
        _controller.SetSystemBackdropConfiguration(_configuration);
        _controller.AddSystemBackdropTarget(connectedTarget);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        (_controller as IDisposable)?.Dispose();
        _controller = null;
    }

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot) =>
        UpdateConfiguration(target, xamlRoot);

    private void UpdateConfiguration(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        var system = GetDefaultSystemBackdropConfiguration(target, xamlRoot);
        _configuration.IsHighContrast = system.IsHighContrast;
        _configuration.HighContrastBackgroundColor = system.HighContrastBackgroundColor;
        _configuration.Theme = Theme;
    }

    private ISystemBackdropControllerWithTargets CreateController()
    {
        ISystemBackdropControllerWithTargets controller = IsMica(_style)
            ? new MicaController { Kind = _style == BackdropStyle.Mica ? MicaKind.Base : MicaKind.BaseAlt }
            : new DesktopAcrylicController { Kind = _style == BackdropStyle.AcrylicThin ? DesktopAcrylicKind.Thin : DesktopAcrylicKind.Base };
        Paint(controller);
        return controller;
    }

    /// <summary>Changing one value switches off the built-in theme colors, so all of them are set.</summary>
    private void Paint(ISystemBackdropControllerWithTargets controller)
    {
        if (_mix is not { } mix) return;
        var (tint, solid) = (Opaque(mix.Tint), Opaque(_solid));
        var (opacity, luminosity) = ((float)mix.TintOpacity, (float)mix.Luminosity);
        if (controller is MicaController mica)
            (mica.TintColor, mica.FallbackColor, mica.TintOpacity, mica.LuminosityOpacity) = (tint, solid, opacity, luminosity);
        else if (controller is DesktopAcrylicController acrylic)
            (acrylic.TintColor, acrylic.FallbackColor, acrylic.TintOpacity, acrylic.LuminosityOpacity) = (tint, solid, opacity, luminosity);
    }

    private static Color Opaque(uint rgb) => Windows.UI.Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
