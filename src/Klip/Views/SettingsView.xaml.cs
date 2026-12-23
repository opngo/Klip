using Klip.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace Klip.Views;

internal interface ISettingsHost
{
    AppSettings Settings { get; }
    string Version { get; }
    bool MicaSupported { get; }
    bool HotkeyWorks { get; }
    bool WinVWorks { get; }
    bool StartWithWindows { get; set; }

    /// <summary>Saves the settings and shows them at once.</summary>
    void ApplyAppearance();

    bool SetWinV(bool enabled);
    bool SetHotkey(int key, int modifiers);

    /// <summary>Releases the global shortcut while the user is typing a new one.</summary>
    void PauseHotkey(bool pause);

    void SaveSettings();
    void SetMaxItems(int count);

    /// <summary>Saves the website settings and loads icons again.</summary>
    void ApplyWebsites();

    void ClearHistory();
}

internal sealed partial class SettingsView : UserControl
{
    private static readonly int[] Sizes = [100, 250, 500, 1000, 2500];
    private static readonly List<DetailRow> Keys =
    [
        new("Paste the selected item", "Enter"), new("Paste one of the first nine items", "Ctrl+1 to Ctrl+9"), new("Copy without pasting", "Ctrl+Enter"),
        new("All actions, including Paste as", "Ctrl+K"), new("Pin or unpin", "Ctrl+P"), new("Delete", "Ctrl+D"), new("Undo delete", "Ctrl+Z"),
        new("Open link or file", "Ctrl+O"), new("Next type filter", "Ctrl+Tab"), new("Settings", "Ctrl+,"),
    ];

    private readonly ISettingsHost _host;
    private readonly Action _close;

    public SettingsView(ISettingsHost host, Action close)
    {
        _host = host;
        _close = close;
        InitializeComponent();
        var s = host.Settings;

        // ---- Window ----
        List<(BackdropStyle, string)> backdrops =
        [
            (BackdropStyle.Acrylic, "Acrylic"), (BackdropStyle.AcrylicDark, "Dark acrylic"), (BackdropStyle.AcrylicLight, "Light acrylic"),
            (BackdropStyle.AcrylicThin, "Thin acrylic"),
        ];
        if (host.MicaSupported)
        {
            backdrops.Add((BackdropStyle.Mica, "Mica"));
            backdrops.Add((BackdropStyle.MicaAlt, "Mica Alt"));
        }
        backdrops.Add((BackdropStyle.Solid, "Solid color"));
        Choices(BackdropBox, s.Backdrop, backdrops, v => { s.Backdrop = v; UpdateDependentCards(); Restyle(); });
        Choices(SeeThroughBox, s.SeeThrough,
            [(SeeThrough.Standard, "Standard"), (SeeThrough.More, "More"), (SeeThrough.Most, "Most")], v => { s.SeeThrough = v; Restyle(); });
        Choices(ThemeBox, s.Theme,
            [(AppTheme.System, "Same as Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark")], v => { s.Theme = v; Restyle(); });
        Choices(PopupSizeBox, s.PopupSize,
            [(PopupSize.Small, "Small"), (PopupSize.Medium, "Medium"), (PopupSize.Large, "Large")], v => { s.PopupSize = v; Restyle(); });
        Choices(PopupPlaceBox, s.PopupPlace,
            [(PopupPlace.Center, "Center"), (PopupPlace.Pointer, "Mouse pointer"), (PopupPlace.BottomRight, "Bottom right")], v => { s.PopupPlace = v; host.SaveSettings(); });
        Toggle(PreviewSwitch, s.ShowPreview, v => { s.ShowPreview = v; UpdateDependentCards(); Restyle(); });
        Toggle(InformationSwitch, s.ShowInformation, v => { s.ShowInformation = v; Restyle(); });
        Toggle(MonospaceSwitch, s.MonospacePreview, v => { s.MonospacePreview = v; Restyle(); });

        // ---- List ----
        Choices(RowSizeBox, s.RowSize,
            [(RowSize.Compact, "Compact"), (RowSize.Small, "Small"), (RowSize.Medium, "Medium"), (RowSize.Large, "Large")], v => { s.RowSize = v; Restyle(); });
        Choices(RowIconsBox, s.RowIcons,
            [(RowIcons.Pictures, "Pictures and icons"), (RowIcons.Types, "Type icons only"), (RowIcons.None, "No icons")], v => { s.RowIcons = v; UpdateDependentCards(); Restyle(); });
        Toggle(ColorIconsSwitch, s.ColorIcons, v => { s.ColorIcons = v; Restyle(); });
        Toggle(BoldSwitch, s.BoldTitles, v => { s.BoldTitles = v; Restyle(); });
        Toggle(LinesSwitch, s.RowLines, v => { s.RowLines = v; Restyle(); });
        Toggle(ButtonsSwitch, s.RowButtons, v => { s.RowButtons = v; Restyle(); });

        // ---- Item effect ----
        Choices(EffectBox, s.Effect,
            [(RowEffect.GradientAndIcon, "Gradient and icon"), (RowEffect.Gradient, "Gradient only"), (RowEffect.Icon, "Large icon only"), (RowEffect.None, "None")],
            v => { s.Effect = v; UpdateDependentCards(); Restyle(); });
        Choices(EffectWhenBox, s.EffectWhen,
            [(EffectWhen.Hover, "On hover"), (EffectWhen.HoverAndSelected, "Hover and selected"), (EffectWhen.Always, "Always")], v => { s.EffectWhen = v; Restyle(); });
        Choices(EffectColorBox, s.EffectColor,
            [(EffectColor.ByType, "By type"), (EffectColor.Accent, "Windows accent"), (EffectColor.Gray, "Gray")], v => { s.EffectColor = v; Restyle(); });
        Choices(ShapeBox, s.GradientShape,
            [(GradientShape.FadeRight, "Strong at the left"), (GradientShape.FadeLeft, "Strong at the right"), (GradientShape.Even, "Even")], v => { s.GradientShape = v; Restyle(); });
        Choices(SpeedBox, s.EffectSpeed,
            [(EffectSpeed.Off, "Off"), (EffectSpeed.Fast, "Fast"), (EffectSpeed.Normal, "Normal"), (EffectSpeed.Slow, "Slow")], v => { s.EffectSpeed = v; Restyle(); });
        Choices(TintBox, s.Tint,
            [(TintStrength.Subtle, "Subtle"), (TintStrength.Normal, "Normal"), (TintStrength.Strong, "Strong")], v => { s.Tint = v; Restyle(); });
        Toggle(RowDetailsSwitch, s.RowDetails, v => { s.RowDetails = v; Restyle(); });

        UpdateDependentCards();

        // ---- Websites ----
        Toggle(IconsSwitch, s.WebsiteIcons, v => { s.WebsiteIcons = v; host.ApplyWebsites(); UpdateDependentCards(); });
        Toggle(IconServiceSwitch, s.IconService, v => { s.IconService = v; host.ApplyWebsites(); });
        Toggle(PagesSwitch, s.WebsitePreviews, v => { s.WebsitePreviews = v; host.ApplyWebsites(); });

        // ---- Shortcuts ----
        Toggle(WinVSwitch, s.WinV, v => WinVError.IsOpen = !host.SetWinV(v));
        WinVError.IsOpen = !host.WinVWorks;
        KlipHotkeyBox.SetHotkey((VirtualKey)s.HotkeyKey, (VirtualKeyModifiers)s.HotkeyModifiers);
        KlipHotkeyBox.HotkeyChanged += (box, _) => HotkeyError.IsOpen = !host.SetHotkey((int)box.Key, (int)box.Modifiers);
        HotkeyError.IsOpen = !host.HotkeyWorks;

        // ---- General ----
        Toggle(SingleClickSwitch, s.SingleClickPaste, v => { s.SingleClickPaste = v; host.SaveSettings(); });
        Toggle(StartupSwitch, host.StartWithWindows, v => host.StartWithWindows = v);
        Choices(SizeBox, s.MaxItems, Sizes.Append(s.MaxItems).Distinct().Order().Select(n => (n, $"{n:N0} items")).ToList(), host.SetMaxItems);
        VersionText.Text = $"Version {host.Version}";
        Logo.Source = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 40, UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "Klip.png")) };
        KeyRows.ItemsSource = Keys;
        AutoHideScrollBar.Attach(Scroller);

        // The settings cover the list, so two sample rows show what a choice does.
        ShowSamples();
        Scroller.ViewChanged += (_, _) => PlaceSamples();
        SizeChanged += (_, _) => PlaceSamples();
        ActualThemeChanged += (_, _) => ShowSamples();

        Loaded += (_, _) => BackButton.Focus(FocusState.Programmatic);
        Unloaded += (_, _) => host.PauseHotkey(false);
    }

    private void Restyle()
    {
        _host.ApplyAppearance();
        ShowSamples();
    }

    private void ShowSamples()
    {
        var style = new RowStyle(_host.Settings, ActualTheme != ElementTheme.Light);
        var now = DateTimeOffset.Now;
        HoverSample.Item = new ClipItem(new() { Kind = ClipKind.Code, Content = "var greeting = \"Hello\";", Source = "Code editor", CopiedAt = now }, style) { IsHovered = true };
        SelectedSample.Item = new ClipItem(new() { Kind = ClipKind.Image, Width = 256, Height = 256, Source = "Browser", CopiedAt = now, Pinned = true }, style)
        {
            IsSelected = true, Thumbnail = style.Icons == RowIcons.Pictures ? Logo.Source : null,
        };
        HoverSample.Replay();
        SelectedSample.Replay();
    }

    /// <summary>Shows the samples below the settings while those about the list are on screen.</summary>
    private void PlaceSamples()
    {
        var content = (UIElement)Scroller.Content;
        double Top(UIElement heading) => heading.TransformToVisual(content).TransformPoint(new()).Y - Scroller.VerticalOffset;
        // Measured against the whole view, so that showing the samples does not change the answer.
        var show = Top(ListHeading) < ActualHeight * 0.45 && Top(WebsitesHeading) > ActualHeight * 0.4;
        Samples.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateDependentCards()
    {
        var backdrop = _host.Settings.Backdrop;
        InformationCard.IsEnabled = _host.Settings.ShowPreview;
        ColorIconsCard.IsEnabled = _host.Settings.RowIcons != RowIcons.None || _host.Settings is { HasLargeIcon: true, HasGradient: false };
        EffectWhenCard.IsEnabled = SpeedCard.IsEnabled = _host.Settings.Effect != RowEffect.None;
        EffectColorCard.IsEnabled = TintCard.IsEnabled = ShapeCard.IsEnabled = _host.Settings.HasGradient;
        SeeThroughCard.IsEnabled = backdrop is not (BackdropStyle.Mica or BackdropStyle.MicaAlt or BackdropStyle.Solid);
        IconServiceCard.IsEnabled = _host.Settings.WebsiteIcons;
        ThemeCard.IsEnabled = backdrop is not (BackdropStyle.AcrylicDark or BackdropStyle.AcrylicLight);
    }

    private static void Choices<T>(ComboBox box, T current, List<(T Value, string Text)> options, Action<T> changed) where T : notnull
    {
        foreach (var (value, text) in options)
        {
            box.Items.Add(new ComboBoxItem { Content = text, Tag = value });
            if (value.Equals(current)) box.SelectedIndex = box.Items.Count - 1;
        }
        if (box.SelectedIndex < 0) box.SelectedIndex = 0; // For example Mica in settings copied to Windows 10
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is ComboBoxItem { Tag: T value }) changed(value); };
    }

    private static void Toggle(ToggleSwitch toggle, bool current, Action<bool> changed)
    {
        toggle.IsOn = current;
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
    }

    private void OnHotkeyFocus(object sender, RoutedEventArgs e) => _host.PauseHotkey(true);

    private void OnHotkeyBlur(object sender, RoutedEventArgs e)
    {
        _host.PauseHotkey(false);
        HotkeyError.IsOpen = !_host.HotkeyWorks;
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        ClearFlyout.Hide();
        _host.ClearHistory();
    }

    private void OnBack(object sender, RoutedEventArgs e) => _close();
}
