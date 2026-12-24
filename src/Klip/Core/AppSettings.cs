using System.Text.Json;
using System.Text.Json.Serialization;

namespace Klip.Core;

public enum BackdropStyle { Acrylic, AcrylicDark, AcrylicLight, AcrylicThin, Mica, MicaAlt, MicaDark, Solid }
public enum AppTheme { System, Light, Dark }
public enum SeeThrough { Standard, More, Most }

/// <summary>Color mixed into the background.</summary>
public enum BackdropTint { None, Accent, Blue, Violet, Pink, Red, Orange, Green, Teal, Custom }
public enum WindowCorners { Round, Small, Square }
public enum WindowBorder { Standard, Accent, None }
public enum PopupSize { Small, Medium, Large }
public enum PopupPlace { Center, Pointer, BottomRight, Top, Bottom }
public enum PreviewPlace { Right, Left }
public enum ListWidth { Narrow, Normal, Wide }
public enum TextSize { Small, Normal, Large, ExtraLarge }
public enum RowSize { Compact, Small, Medium, Large }
public enum TintStrength { Off, Subtle, Normal, Strong }

/// <summary>What stands before the title of a row.</summary>
public enum RowIcons { Pictures, Types, None }

/// <summary>What lights up a row.</summary>
public enum RowEffect { GradientAndIcon, Gradient, Icon, None }
public enum EffectWhen { Hover, HoverAndSelected, Always }
public enum EffectColor { ByType, Accent, Gray, Custom }
public enum GradientShape { FadeRight, FadeLeft, Even }
public enum EffectSpeed { Off, Fast, Normal, Slow }

public sealed class AppSettings
{
    // ---- Appearance ----

    public BackdropStyle Backdrop { get; set; } = BackdropStyle.Acrylic;
    public SeeThrough SeeThrough { get; set; } = SeeThrough.Standard;
    public AppTheme Theme { get; set; } = AppTheme.System;
    public BackdropTint BackdropTint { get; set; } = BackdropTint.None;

    /// <summary>#RRGGBB, used when <see cref="BackdropTint"/> is Custom.</summary>
    public string CustomTint { get; set; } = "#5B3DF5";

    public WindowCorners WindowCorners { get; set; } = WindowCorners.Round;
    public WindowBorder WindowBorder { get; set; } = WindowBorder.Standard;
    public PopupSize PopupSize { get; set; } = PopupSize.Small;
    public PopupPlace PopupPlace { get; set; } = PopupPlace.Center;
    public bool ShowPreview { get; set; } = true;
    public PreviewPlace PreviewPlace { get; set; } = PreviewPlace.Right;
    public ListWidth ListWidth { get; set; } = ListWidth.Normal;
    public bool MonospacePreview { get; set; } = true;
    public TextSize PreviewText { get; set; } = TextSize.Normal;

    /// <summary>Off: long lines run on and the preview scrolls sideways.</summary>
    public bool WrapPreview { get; set; } = true;

    /// <summary>The table below the preview.</summary>
    public bool ShowInformation { get; set; } = true;

    // ---- List ----

    public RowSize RowSize { get; set; } = RowSize.Medium;
    public RowIcons RowIcons { get; set; } = RowIcons.Pictures;
    public bool ColorIcons { get; set; }
    public bool BoldTitles { get; set; } = true;
    public bool RowLines { get; set; } = true;

    /// <summary>Pin and Delete on the row under the pointer.</summary>
    public bool RowButtons { get; set; } = true;

    /// <summary>Second line in each row: the app it came from and when.</summary>
    public bool RowDetails { get; set; }

    /// <summary>Lines of text per row, 1 to 3.</summary>
    public int TitleLines { get; set; } = 1;

    /// <summary>1 to 9 on the first rows, for Ctrl+1 to Ctrl+9.</summary>
    public bool RowNumbers { get; set; }

    // ---- Item effect ----

    public RowEffect Effect { get; set; } = RowEffect.GradientAndIcon;
    public EffectWhen EffectWhen { get; set; } = EffectWhen.Hover;
    public EffectColor EffectColor { get; set; } = EffectColor.ByType;
    /// <summary>#RRGGBB, used when <see cref="EffectColor"/> is Custom.</summary>
    public string CustomEffect { get; set; } = "#FF6A3D";

    public GradientShape GradientShape { get; set; } = GradientShape.FadeRight;
    public TintStrength Tint { get; set; } = TintStrength.Normal;
    public EffectSpeed EffectSpeed { get; set; } = EffectSpeed.Normal;

    /// <summary>Only read from settings of 1.2.0 and older, where <see cref="Effect"/> was this switch and "Off" in <see cref="Tint"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LargeIcons { get; set; }

    [JsonIgnore]
    public bool HasGradient => Effect is RowEffect.GradientAndIcon or RowEffect.Gradient;

    [JsonIgnore]
    public bool HasLargeIcon => Effect is RowEffect.GradientAndIcon or RowEffect.Icon;

    // ---- Shortcuts and behavior ----

    /// <summary>Open Klip with Win+V, in place of the clipboard panel of Windows.</summary>
    public bool WinV { get; set; } = true;

    /// <summary>Windows virtual-key code of the second shortcut. Default: V.</summary>
    public int HotkeyKey { get; set; } = 0x56;

    /// <summary>Windows.System.VirtualKeyModifiers flags. Default: Alt (2) + Shift (4).</summary>
    public int HotkeyModifiers { get; set; } = 2 | 4;

    public bool SingleClickPaste { get; set; }

    /// <summary>A pasted or copied item becomes the newest one.</summary>
    public bool MoveUsedToTop { get; set; } = true;

    public int MaxItems { get; set; } = 500;

    /// <summary>Items older than this are deleted, unless pinned. 0 keeps them.</summary>
    public int MaxDays { get; set; }

    public bool SaveImages { get; set; } = true;
    public bool SaveFiles { get; set; } = true;

    /// <summary>Names of apps whose copies are not saved.</summary>
    public List<string> IgnoredApps { get; set; } = [];

    /// <summary>Get the icon of each copied link from its website.</summary>
    public bool WebsiteIcons { get; set; } = true;

    /// <summary>Get title and cover image of a link from its website when it is selected.</summary>
    public bool WebsitePreviews { get; set; } = true;

    /// <summary>Ask DuckDuckGo for icons a website refuses to give. Off by default, because it tells DuckDuckGo the host name.</summary>
    public bool IconService { get; set; }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>The theme to use. A dark or light background decides it, because its text has to stay readable.</summary>
    [JsonIgnore]
    public AppTheme EffectiveTheme => Backdrop switch
    {
        BackdropStyle.AcrylicDark or BackdropStyle.MicaDark => AppTheme.Dark,
        BackdropStyle.AcrylicLight => AppTheme.Light,
        _ => Theme,
    };

    public static AppSettings Load(string file)
    {
        try
        {
            var s = File.Exists(file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Json) ?? new() : new();
            s.MaxItems = Math.Clamp(s.MaxItems, 10, 10_000);
            s.MaxDays = Math.Clamp(s.MaxDays, 0, 3650);
            s.TitleLines = Math.Clamp(s.TitleLines, 1, 3);
            s.IgnoredApps ??= [];
            s.TakeOverOldEffect();
            return s;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    private void TakeOverOldEffect()
    {
        if (LargeIcons is null && Tint != TintStrength.Off) return;
        var icon = LargeIcons ?? HasLargeIcon;
        Effect = Tint == TintStrength.Off ? icon ? RowEffect.Icon : RowEffect.None : icon ? RowEffect.GradientAndIcon : RowEffect.Gradient;
        if (Tint == TintStrength.Off) Tint = TintStrength.Normal;
        LargeIcons = null;
    }

    public bool Ignores(string app) => IgnoredApps.Contains(app, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether something copied should go into the history.</summary>
    public bool Saves(ClipKind kind, string app) => !Ignores(app) && kind switch
    {
        ClipKind.Image => SaveImages,
        ClipKind.File => SaveFiles,
        _ => true,
    };

    public void Save(string file)
    {
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, file, overwrite: true);
    }
}
