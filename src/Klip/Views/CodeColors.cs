using Klip.Core;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Klip.Views;

/// <summary>Colors for code, close to those of Visual Studio Code.</summary>
internal static class CodeColors
{
    private static readonly Dictionary<uint, Brush> Brushes = [];

    /// <summary>Replaces <paramref name="target"/> with the code in color.</summary>
    public static void Show(InlineCollection target, string code, CodeLanguage language, bool dark)
    {
        target.Clear();
        if (IsHighContrast()) language = CodeLanguage.None;
        foreach (var token in SyntaxHighlighter.Tokenize(code, language))
        {
            var run = new Run { Text = code.Substring(token.Start, token.Length) };
            if (Rgb(token.Kind, dark) is { } rgb) run.Foreground = BrushFor(rgb);
            target.Add(run);
        }
    }

    private static bool IsHighContrast()
    {
        try { return new AccessibilitySettings().HighContrast; }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { return false; }
    }

    private static Brush BrushFor(uint rgb)
    {
        if (!Brushes.TryGetValue(rgb, out var brush))
            Brushes[rgb] = brush = new SolidColorBrush(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        return brush;
    }

    private static uint? Rgb(TokenKind kind, bool dark) => kind switch
    {
        TokenKind.Keyword => dark ? 0x6CB6F5u : 0x0000E0,
        TokenKind.Type => dark ? 0x4EC9B0u : 0x1C6E85,
        TokenKind.Function => dark ? 0xDCDCAAu : 0x795E26,
        TokenKind.String => dark ? 0xE0A083u : 0xA31515,
        TokenKind.Number => dark ? 0xB5CEA8u : 0x087A50,
        TokenKind.Comment => dark ? 0x7FAF6Bu : 0x007000,
        TokenKind.Name => dark ? 0x9CDCFEu : 0x001080,
        TokenKind.Attribute => dark ? 0xC8A2E8u : 0x9B2393,
        TokenKind.Added => dark ? 0x7FCB86u : 0x116329,
        TokenKind.Removed => dark ? 0xF28B82u : 0xB3261E,
        _ => null,
    };
}
