using Klip.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Klip.Views;

public sealed partial class EditView : UserControl
{
    private readonly string _original;
    private readonly string _newLine;

    /// <param name="entry">Null for a new item.</param>
    /// <param name="draft">Text to go on with, instead of that of the entry.</param>
    public EditView(ClipEntry? entry, AppSettings settings, string? draft = null)
    {
        InitializeComponent();
        Entry = entry;
        var text = entry?.Content ?? "";
        // A text box knows only one kind of line ending. The one the text came with is put back when saving.
        _newLine = text.Contains('\n') && !text.Contains("\r\n") ? "\n" : "\r\n";
        _original = text.ReplaceLineEndings(_newLine);
        Heading.Text = entry is null ? "New item" : "Edit item";
        Editor.FontSize = Layouts.PreviewText(settings.PreviewText);
        if (entry?.Kind == ClipKind.Code || settings.MonospacePreview) Editor.FontFamily = (FontFamily)Application.Current.Resources["KlipMonoFont"];
        Editor.Text = draft ?? text;
        Editor.SelectionStart = Editor.Text.Length;
        UpdateButton();
        Loaded += (_, _) => FocusEditor();
    }

    public event Action? Save;
    public event Action? Cancel;

    public ClipEntry? Entry { get; }

    public string Text => Editor.Text.ReplaceLineEndings(_newLine);

    public bool HasChanges => Text != _original;

    public bool CanSave => HasChanges && !string.IsNullOrWhiteSpace(Editor.Text);

    public void FocusEditor() => Editor.Focus(FocusState.Programmatic);

    private void UpdateButton() => SaveButton.IsEnabled = CanSave;

    private void OnTextChanged(object sender, TextChangedEventArgs e) => UpdateButton();

    private void OnSave(object sender, RoutedEventArgs e) => Save?.Invoke();

    private void OnCancel(object sender, RoutedEventArgs e) => Cancel?.Invoke();
}
