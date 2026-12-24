using System.ComponentModel;
using System.Runtime.CompilerServices;
using Klip.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
using FontWeights = Microsoft.UI.Text.FontWeights;

namespace Klip.Views;

/// <summary>One choice in the filter. A null kind means every type.</summary>
public sealed record FilterOption(string Name, ClipKind? Kind, bool PinnedOnly = false)
{
    public string Glyph { get; } = PinnedOnly ? "\uE718" : EntryLook.GlyphFor(Kind);

    public bool Accepts(ClipEntry entry) => (Kind is null || entry.Kind == Kind) && (!PinnedOnly || entry.Pinned);
}

/// <summary>How rows look. Shared by all rows and replaced when a setting or the theme changes.</summary>
public sealed class RowStyle
{
    private const double IconGap = 10;
    private static readonly UISettings Windows = new();
    private readonly Dictionary<uint, Brush?> _gradients = [];
    private readonly AppSettings _settings;
    private readonly double _opacity;
    private readonly uint _accent;
    private readonly bool _dark;
    private readonly double _pace;

    public RowStyle(AppSettings settings, bool dark)
    {
        (_settings, _dark) = (settings, dark);
        (Height, TitleSize, IconSize, LargeIconSize) = Layouts.Row(settings.RowSize, settings.RowDetails, settings.TitleLines);
        TitleLines = settings.TitleLines;
        Numbers = settings.RowNumbers;
        LargeIcons = settings.HasLargeIcon;
        Details = settings.RowDetails;
        Buttons = settings.RowButtons;
        Icons = settings.RowIcons;
        When = settings.EffectWhen;
        ColorIcons = settings.ColorIcons;
        ColorLargeIcons = settings is { ColorIcons: true, HasGradient: false }; // On a gradient of the same color it would vanish.
        TitleWeight = settings.BoldTitles ? FontWeights.SemiBold : FontWeights.Normal;
        Line = new Thickness(0, 0, 0, settings.RowLines ? 1 : 0);
        LargeIconTop = (Height - LargeIconSize) / 2;
        LargeIconWidth = Math.Round(LargeIconSize * 0.88);
        var icon = LargeIcons ? LargeIconWidth : 0;
        var buttons = Buttons ? 2 * ButtonWidth : 0;
        ButtonMargin = new Thickness(0, 0, icon, 0);
        LitTextMargin = icon == 0 ? TextMargin : new Thickness(0, 0, icon + 4, 0);
        HoverTextMargin = icon + buttons == 0 ? TextMargin : new Thickness(0, 0, icon + buttons + 4, 0);
        LargeIconOpacity = ColorLargeIcons ? 1 : dark ? 0.9 : 0.6; // Black on light is a harder contrast than white on dark.
        _opacity = settings.Tint switch
        {
            TintStrength.Subtle => 0.28,
            TintStrength.Strong => 0.85,
            _ => 0.55,
        } * (dark ? 1 : 0.8);
        _pace = settings.EffectSpeed switch
        {
            EffectSpeed.Off => 0,
            EffectSpeed.Fast => 0.55,
            EffectSpeed.Slow => 1.8,
            _ => 1,
        };
        _accent = WindowsAccent;
    }

    /// <summary>The accent color chosen in Windows.</summary>
    public static uint WindowsAccent => Windows.GetColorValue(UIColorType.Accent) is var c ? (uint)(c.R << 16 | c.G << 8 | c.B) : 0;

    public double Height { get; }
    public double TitleSize { get; }
    public FontWeight TitleWeight { get; }
    public int TitleLines { get; }
    public TextWrapping TitleWrapping => TitleLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
    public double IconSize { get; }
    public double LetterSize => Math.Round(IconSize * 0.62);
    public double LargeIconSize { get; }
    public double LargeIconTop { get; }
    public double LargeIconWidth { get; }
    public double LargeIconOpacity { get; }
    public double ButtonWidth => 32;

    /// <summary>Durations are multiplied by this. Windows has its own switch for animations, which wins.</summary>
    public double Pace => Windows.AnimationsEnabled ? _pace : 0;

    /// <summary>Text uses the whole row, until the effect or the pointer brings up something at the right.</summary>
    public Thickness TextMargin { get; } = new(0, 0, 14, 0);
    public Thickness LitTextMargin { get; }
    public Thickness HoverTextMargin { get; }
    public Thickness ButtonMargin { get; }
    public Thickness IconMargin { get; } = new(0, 0, IconGap, 0);
    public Thickness Line { get; }
    public RowIcons Icons { get; }
    public EffectWhen When { get; }
    public bool HasIcons => Icons != RowIcons.None;
    public bool ColorIcons { get; }
    public bool ColorLargeIcons { get; }
    public bool PlainLargeIcons => !ColorLargeIcons;
    public bool LargeIcons { get; }
    public bool Buttons { get; }
    public bool Details { get; }
    public bool Numbers { get; }

    public static Brush Solid(uint rgb) => new SolidColorBrush(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    /// <summary>Lies behind a lit row. Stronger on the side the user chose, fading out toward the other.</summary>
    public Brush? Gradient(uint own)
    {
        if (!_settings.HasGradient) return null;
        var rgb = EntryLook.GradientColor(own, _accent, _settings.EffectColor, _dark, BackdropColors.Parse(_settings.CustomEffect));
        if (_gradients.TryGetValue(rgb, out var known)) return known;
        if (_settings.GradientShape == GradientShape.Even) return _gradients[rgb] = new SolidColorBrush(Shade(0.75));
        var flip = _settings.GradientShape == GradientShape.FadeLeft;
        return _gradients[rgb] = new LinearGradientBrush
        {
            StartPoint = new Point(flip ? 1 : 0, 0),
            EndPoint = new Point(flip ? 0 : 1, 0),
            GradientStops = { Stop(0, 1), Stop(0.3, 0.93), Stop(0.55, 0.5), Stop(0.75, 0.15), Stop(0.92, 0) },
        };

        GradientStop Stop(double offset, double share) => new() { Offset = offset, Color = Shade(share) };
        Color Shade(double share) => Color.FromArgb((byte)(255 * _opacity * share), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }
}

/// <summary>A history entry prepared for display in the list.</summary>
public sealed partial class ClipItem : INotifyPropertyChanged
{
    private (bool Pinned, DateTimeOffset CopiedAt, int CopyCount) _state;
    private CodeLanguage? _language;
    private readonly string _content;

    public ClipItem(ClipEntry entry, RowStyle style)
    {
        Entry = entry;
        _content = entry.Content;
        Style = style;
        Title = ClipDetails.Title(entry, style.TitleLines);
        _state = StateOf(entry);
        IsPinned = entry.Pinned;
        Details = DetailsOf(entry);
        var look = EntryLook.For(entry);
        Glyph = look.Glyph;
        Gradient = style.Gradient(look.Rgb);
        if (style.ColorIcons) IconBrush = RowStyle.Solid(look.Rgb);
        if (entry.Kind == ClipKind.Color && ColorValue.TryParse(entry.Content, out var c))
            Swatch = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ClipEntry Entry { get; private set; }
    public RowStyle Style { get; }
    public string Title { get; }
    public string Glyph { get; }
    public Brush? Gradient { get; }
    public Brush? IconBrush { get; }
    public Brush? Swatch { get; }
    public bool HasSwatch => Swatch is not null && Style.Icons == RowIcons.Pictures;
    public string PinLabel => IsPinned ? "Unpin" : "Pin to top";
    public string PinGlyph => IsPinned ? "\uE77A" : "\uE718";
    private bool NeedsGlyph => Thumbnail is null && !HasSwatch && Letter.Length == 0;
    public bool ShowGlyph => NeedsGlyph && !Style.ColorIcons;
    public bool ShowColorGlyph => NeedsGlyph && Style.ColorIcons;
    public bool HasThumbnail => Thumbnail is not null;
    public Stretch ThumbnailStretch => Entry.Kind == ClipKind.Image ? Stretch.UniformToFill : Stretch.Uniform;
    public bool HasLetter => Letter.Length > 0 && Thumbnail is null;
    public Thickness TextMargin => IsHovered ? Style.HoverTextMargin : IsLit ? Style.LitTextMargin : Style.TextMargin;

    /// <summary>
    /// Pinned as the row shows it. The entry itself cannot tell: the window changes it before the list hears of it.
    /// </summary>
    public bool IsPinned
    {
        get;
        private set
        {
            if (field == value) return;
            field = value;
            Changed();
            Changed(nameof(PinLabel));
            Changed(nameof(PinGlyph));
        }
    }

    public string Details { get; private set { if (field == value) return; field = value; Changed(); } } = "";

    /// <summary>The digit that pastes this row together with Ctrl, or nothing.</summary>
    public string Number { get; set { if (field == value) return; field = value; Changed(); } } = "";

    /// <summary>The pointer is over the row.</summary>
    public bool IsHovered { get; set { if (field == value) return; field = value; Changed(); LightChanged(); } }

    /// <summary>The row is the selected one.</summary>
    public bool IsSelected { get; set { if (field == value) return; field = value; Changed(); LightChanged(); } }

    public bool ShowButtons => IsHovered && Style.Buttons;

    /// <summary>The row shows its gradient and large icon.</summary>
    public bool IsLit => IsHovered || Style.When == EffectWhen.Always || (Style.When == EffectWhen.HoverAndSelected && IsSelected);

    private void LightChanged()
    {
        Changed(nameof(IsLit));
        Changed(nameof(ShowButtons));
        Changed(nameof(TextMargin));
    }

    /// <summary>Set once the row is on screen, so opening Klip never decodes images nobody sees.</summary>
    public ImageSource? Thumbnail
    {
        get;
        set
        {
            field = value;
            Changed();
            Changed(nameof(HasThumbnail));
            Changed(nameof(ShowGlyph));
            Changed(nameof(ShowColorGlyph));
            Changed(nameof(HasLetter));
        }
    }

    /// <summary>Stands in for the icon of a website that has none.</summary>
    public string Letter
    {
        get;
        set
        {
            field = value;
            Changed();
            Changed(nameof(ShowGlyph));
            Changed(nameof(ShowColorGlyph));
            Changed(nameof(HasLetter));
        }
    } = "";

    /// <summary>Behind a letter, or behind an icon that would vanish against the window.</summary>
    public Brush? IconPlate { get; set { field = value; Changed(); } }

    public Thickness IconPadding { get; set { field = value; Changed(); } }

    /// <summary>Language of code, worked out when it is first shown.</summary>
    public CodeLanguage Language => _language ??= Entry.Kind == ClipKind.Code ? LanguageDetector.Detect(Entry.Content) : CodeLanguage.None;

    /// <summary>Title of the website, once the preview has loaded it.</summary>
    public string? PageTitle { get; set; }

    public bool ThumbnailRequested { get; set; }

    /// <summary>False once the text was edited. Then the row has to be made again.</summary>
    public bool Shows(ClipEntry entry) => _content == entry.Content;

    /// <summary>Takes the current state of the same entry. True when something about it is new.</summary>
    public bool Refresh(ClipEntry entry)
    {
        Entry = entry;
        var state = StateOf(entry);
        if (state == _state) return false;
        _state = state;
        IsPinned = entry.Pinned;
        Details = DetailsOf(entry);
        return true;
    }

    private static (bool, DateTimeOffset, int) StateOf(ClipEntry entry) => (entry.Pinned, entry.CopiedAt, entry.CopyCount);

    private string DetailsOf(ClipEntry entry) => Style.Details ? $"{entry.Source}, {ClipDetails.FormatTime(entry.CopiedAt, DateTimeOffset.Now)}" : "";

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => $"{Entry.Kind}, {Title}{(IsPinned ? ", pinned" : "")}";

    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
