using Klip.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;
using Windows.UI;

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

    /// <summary>0 keeps items for ever.</summary>
    void SetMaxDays(int days);

    /// <summary>Apps something was copied in, and those that are ignored.</summary>
    List<string> KnownApps { get; }

    void SetIgnored(string app, bool ignored);

    /// <summary>Shows the settings again after many of them changed at once.</summary>
    void ReopenSettings();

    /// <summary>Saves the website settings and loads icons again.</summary>
    void ApplyWebsites();

    void ClearHistory();
}

internal sealed partial class SettingsView : UserControl
{
    private static readonly int[] Sizes = [100, 250, 500, 1000, 2500];
    private static readonly int[] Days = [0, 1, 7, 30, 90];
    private static readonly List<DetailRow> Keys =
    [
        new("Paste the selected item", "Enter"), new("Paste one of the first nine items", "Ctrl+1 to Ctrl+9"), new("Copy without pasting", "Ctrl+Enter"),
        new("All actions, including Paste as", "Ctrl+K"), new("Pin or unpin", "Ctrl+P"), new("Delete", "Ctrl+D"), new("Undo", "Ctrl+Z"),
        new("Edit text", "Ctrl+E"), new("Write a new item", "Ctrl+N"), new("Open link or file", "Ctrl+O"), new("Next filter", "Ctrl+Tab"), new("Settings", "Ctrl+,"),
    ];

    private readonly ISettingsHost _host;
    private readonly Action _close;

    public SettingsView(ISettingsHost host, Action close)
    {
        _host = host;
        _close = close;
        InitializeComponent();
        var s = host.Settings;

        // ---- Look ----
        var looks = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (var look in Looks.All)
        {
            var item = new MenuFlyoutItem { Text = look.Name, MinWidth = 168 };
            item.Click += (_, _) =>
            {
                Looks.Apply(look, s);
                host.ApplyAppearance();
                host.ReopenSettings();
            };
            looks.Items.Add(item);
        }
        LookButton.Flyout = looks;

        // ---- Window ----
        List<(BackdropStyle, string)> backdrops =
        [
            (BackdropStyle.Acrylic, "Acrylic"), (BackdropStyle.AcrylicDark, "Dark acrylic"), (BackdropStyle.AcrylicLight, "Light acrylic"),
            (BackdropStyle.AcrylicThin, "Thin acrylic"), (BackdropStyle.Mica, "Mica"), (BackdropStyle.MicaDark, "Dark Mica"), (BackdropStyle.MicaAlt, "Mica Alt"),
            (BackdropStyle.Solid, "Solid color"),
        ];
        if (!host.MicaSupported) BackdropCard.Description = "Acrylic blurs what is behind Klip. Mica needs Windows 11, so Klip uses acrylic for it here.";
        Choices(BackdropBox, s.Backdrop, backdrops, v => { s.Backdrop = v; UpdateDependentCards(); Restyle(); });
        Choices(SeeThroughBox, s.SeeThrough,
            [(SeeThrough.Standard, "Standard"), (SeeThrough.More, "More"), (SeeThrough.Most, "Most")], v => { s.SeeThrough = v; Restyle(); });
        Choices(BackdropTintBox, s.BackdropTint,
            [
                (BackdropTint.None, "None"), (BackdropTint.Accent, "Windows accent"), (BackdropTint.Blue, "Blue"), (BackdropTint.Violet, "Violet"), (BackdropTint.Pink, "Pink"),
                (BackdropTint.Red, "Red"), (BackdropTint.Orange, "Orange"), (BackdropTint.Green, "Green"), (BackdropTint.Teal, "Teal"), (BackdropTint.Custom, "Custom"),
            ], v => { s.BackdropTint = v; UpdateDependentCards(); Restyle(); });
        ColorChoice(TintColorButton, s.CustomTint, v => s.CustomTint = v);
        Choices(CornersBox, s.WindowCorners,
            [(WindowCorners.Round, "Round"), (WindowCorners.Small, "Slightly round"), (WindowCorners.Square, "Square")], v => { s.WindowCorners = v; Restyle(); });
        Choices(BorderBox, s.WindowBorder,
            [(WindowBorder.Standard, "Standard"), (WindowBorder.Accent, "Windows accent"), (WindowBorder.None, "None")], v => { s.WindowBorder = v; Restyle(); });
        Choices(ThemeBox, s.Theme,
            [(AppTheme.System, "Same as Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark")], v => { s.Theme = v; Restyle(); });
        Choices(PopupSizeBox, s.PopupSize,
            [(PopupSize.Small, "Small"), (PopupSize.Medium, "Medium"), (PopupSize.Large, "Large")], v => { s.PopupSize = v; Restyle(); });
        Choices(PopupPlaceBox, s.PopupPlace,
            [(PopupPlace.Center, "Center"), (PopupPlace.Top, "Top"), (PopupPlace.Bottom, "Bottom"), (PopupPlace.BottomRight, "Bottom right"), (PopupPlace.Pointer, "Mouse pointer")], v => { s.PopupPlace = v; host.SaveSettings(); });

        // ---- Preview ----
        Toggle(PreviewSwitch, s.ShowPreview, v => { s.ShowPreview = v; UpdateDependentCards(); Restyle(); });
        Choices(PreviewPlaceBox, s.PreviewPlace, [(PreviewPlace.Right, "Right"), (PreviewPlace.Left, "Left")], v => { s.PreviewPlace = v; Restyle(); });
        Choices(ListWidthBox, s.ListWidth,
            [(ListWidth.Narrow, "Narrow"), (ListWidth.Normal, "Normal"), (ListWidth.Wide, "Wide")], v => { s.ListWidth = v; Restyle(); });
        Choices(PreviewTextBox, s.PreviewText,
            [(TextSize.Small, "Small"), (TextSize.Normal, "Normal"), (TextSize.Large, "Large"), (TextSize.ExtraLarge, "Very large")], v => { s.PreviewText = v; Restyle(); });
        Toggle(WrapSwitch, s.WrapPreview, v => { s.WrapPreview = v; Restyle(); });
        Toggle(InformationSwitch, s.ShowInformation, v => { s.ShowInformation = v; Restyle(); });
        Toggle(MonospaceSwitch, s.MonospacePreview, v => { s.MonospacePreview = v; Restyle(); });

        // ---- List ----
        Choices(RowSizeBox, s.RowSize,
            [(RowSize.Compact, "Compact"), (RowSize.Small, "Small"), (RowSize.Medium, "Medium"), (RowSize.Large, "Large")], v => { s.RowSize = v; Restyle(); });
        Choices(TitleLinesBox, s.TitleLines, [(1, "One line"), (2, "Two lines"), (3, "Three lines")], v => { s.TitleLines = v; Restyle(); });
        Toggle(NumbersSwitch, s.RowNumbers, v => { s.RowNumbers = v; Restyle(); });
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
            [(EffectColor.ByType, "By type"), (EffectColor.Accent, "Windows accent"), (EffectColor.Gray, "Gray"), (EffectColor.Custom, "Custom")],
            v => { s.EffectColor = v; UpdateDependentCards(); Restyle(); });
        ColorChoice(EffectColorButton, s.CustomEffect, v => s.CustomEffect = v);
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

        // ---- History ----
        Toggle(SaveImagesSwitch, s.SaveImages, v => { s.SaveImages = v; host.SaveSettings(); });
        Toggle(SaveFilesSwitch, s.SaveFiles, v => { s.SaveFiles = v; host.SaveSettings(); });
        ShowIgnoredCount();
        Choices(MaxDaysBox, s.MaxDays,
            Days.Append(s.MaxDays).Distinct().Order().Select(n => (n, n == 0 ? "Never" : n == 1 ? "After 1 day" : $"After {n} days")).ToList(), host.SetMaxDays);

        // ---- General ----
        Toggle(MoveUsedSwitch, s.MoveUsedToTop, v => { s.MoveUsedToTop = v; host.SaveSettings(); });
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
        HoverSample.Item = new ClipItem(new() { Kind = ClipKind.Code, Content = "var greeting = \"Hello\";", Source = "Code editor", CopiedAt = now }, style) { IsHovered = true, Number = "1" };
        SelectedSample.Item = new ClipItem(new() { Kind = ClipKind.Image, Width = 256, Height = 256, Source = "Browser", CopiedAt = now, Pinned = true }, style)
        {
            IsSelected = true, Number = "2", Thumbnail = style.Icons == RowIcons.Pictures ? Logo.Source : null,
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
        InformationCard.IsEnabled = PreviewPlaceCard.IsEnabled = ListWidthCard.IsEnabled = _host.Settings.ShowPreview;
        ColorIconsCard.IsEnabled = _host.Settings.RowIcons != RowIcons.None || _host.Settings is { HasLargeIcon: true, HasGradient: false };
        EffectWhenCard.IsEnabled = SpeedCard.IsEnabled = _host.Settings.Effect != RowEffect.None;
        EffectColorCard.IsEnabled = TintCard.IsEnabled = ShapeCard.IsEnabled = _host.Settings.HasGradient;
        SeeThroughCard.IsEnabled = backdrop != BackdropStyle.Solid;
        TintColorButton.Visibility = _host.Settings.BackdropTint == BackdropTint.Custom ? Visibility.Visible : Visibility.Collapsed;
        EffectColorButton.Visibility = _host.Settings.EffectColor == EffectColor.Custom ? Visibility.Visible : Visibility.Collapsed;
        IconServiceCard.IsEnabled = _host.Settings.WebsiteIcons;
        ThemeCard.IsEnabled = backdrop is not (BackdropStyle.AcrylicDark or BackdropStyle.AcrylicLight or BackdropStyle.MicaDark);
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

    /// <summary>A button that shows a color and opens the color picker.</summary>
    private void ColorChoice(Button button, string current, Action<string> changed)
    {
        var sample = (Border)button.Content;
        sample.Background = RowStyle.Solid(BackdropColors.Parse(current));

        // Dragging in the picker reports many colors a second. The window follows a few times a second.
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(80);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Restyle();

        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight, ShouldConstrainToRootBounds = false };
        flyout.Opening += (_, _) =>
        {
            if (flyout.Content is not null) return;
            var start = BackdropColors.Parse(current);
            var picker = new ColorPicker
            {
                Color = Color.FromArgb(255, (byte)(start >> 16), (byte)(start >> 8), (byte)start),
                IsAlphaEnabled = false, IsColorPreviewVisible = false, IsColorChannelTextInputVisible = false,
            };
            picker.ColorChanged += (_, e) =>
            {
                var rgb = (uint)(e.NewColor.R << 16 | e.NewColor.G << 8 | e.NewColor.B);
                sample.Background = RowStyle.Solid(rgb);
                changed(BackdropColors.Format(rgb));
                if (!timer.IsRunning) timer.Start();
            };
            flyout.Content = picker;
        };
        button.Flyout = flyout;
    }

    private void ShowIgnoredCount() => IgnoredButton.Content = _host.Settings.IgnoredApps.Count switch { 0 => "None", 1 => _host.Settings.IgnoredApps[0], var n => $"{n} apps" };

    private void OnIgnoredOpening(object? sender, object e)
    {
        IgnoredList.Children.Clear();
        foreach (var app in _host.KnownApps)
        {
            var box = new CheckBox { Content = app, IsChecked = _host.Settings.Ignores(app) };
            box.Click += (_, _) => { _host.SetIgnored(app, box.IsChecked == true); ShowIgnoredCount(); };
            IgnoredList.Children.Add(box);
        }
        if (IgnoredList.Children.Count == 0) IgnoredList.Children.Add(new TextBlock { Text = "Apps show up here once you copied something in them.", TextWrapping = TextWrapping.Wrap, MaxWidth = 220 });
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
