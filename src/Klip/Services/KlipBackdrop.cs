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
internal sealed partial class KlipBackdrop(BackdropStyle style, SeeThrough seeThrough, bool dark) : SystemBackdrop
{
    private readonly SystemBackdropConfiguration _configuration = new() { IsInputActive = true };
    private ISystemBackdropControllerWithTargets? _controller;

    /// <returns>Null when the background should be solid, by choice or because Windows lacks the effect.</returns>
    public static KlipBackdrop? Create(AppSettings settings, bool dark)
    {
        var style = settings.Backdrop;
        if (style is BackdropStyle.Mica or BackdropStyle.MicaAlt && !MicaController.IsSupported()) style = BackdropStyle.Acrylic; // Windows 10
        if (style == BackdropStyle.Solid || (style is not (BackdropStyle.Mica or BackdropStyle.MicaAlt) && !DesktopAcrylicController.IsSupported())) return null;
        return new KlipBackdrop(style, settings.SeeThrough, dark);
    }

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
        _configuration.Theme = dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;
    }

    private ISystemBackdropControllerWithTargets CreateController()
    {
        if (style is BackdropStyle.Mica or BackdropStyle.MicaAlt)
            return new MicaController { Kind = style == BackdropStyle.Mica ? MicaKind.Base : MicaKind.BaseAlt };

        var acrylic = new DesktopAcrylicController { Kind = style == BackdropStyle.AcrylicThin ? DesktopAcrylicKind.Thin : DesktopAcrylicKind.Base };
        if (seeThrough != SeeThrough.Standard)
        {
            // Changing one value switches off the built-in theme colors, so all of them are set.
            acrylic.TintColor = acrylic.FallbackColor = dark ? Color.FromArgb(255, 0x20, 0x20, 0x20) : Color.FromArgb(255, 0xF3, 0xF3, 0xF3);
            (acrylic.TintOpacity, acrylic.LuminosityOpacity) = seeThrough == SeeThrough.More ? (0.3f, 0.75f) : (0.1f, 0.5f);
        }
        return acrylic;
    }
}
