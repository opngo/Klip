using System.Collections.ObjectModel;
using Klip.Core;
using Klip.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using DispatcherQueuePriority = Microsoft.UI.Dispatching.DispatcherQueuePriority;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace Klip.Views;

/// <summary>Icon file of a website, and whether it is so dark or light that it needs a plate behind it.</summary>
public sealed record WebsiteIcon(string File, bool IsDark, bool IsLight);

/// <summary>What the view asks its window to do. Keeps Win32 out of the UI.</summary>
public interface IMainViewHost
{
    string GetImagePath(ClipEntry entry);
    Task<WebsiteIcon?> GetWebsiteIconAsync(Uri uri);
    Task<SitePage?> GetWebsitePageAsync(Uri uri);

    /// <summary>Size in pixels, or null when the file is not a readable image.</summary>
    Task<(int Width, int Height)?> GetImageSizeAsync(string file);

    void Paste(ClipEntry entry);

    /// <summary>Pastes another form of the entry.</summary>
    void PasteText(ClipEntry entry, string text);

    void Copy(ClipEntry entry);
    void SetPinned(ClipEntry entry, bool pinned);
    void Delete(ClipEntry entry);

    /// <summary>Saves changed text, or a new item when there is no entry.</summary>
    void SaveText(ClipEntry? entry, string text);

    /// <summary>Stops saving what is copied in an app.</summary>
    void IgnoreApp(string app);

    /// <summary>Brings back what was deleted last. False when there is nothing.</summary>
    bool UndoDelete();

    void Open(ClipEntry entry);
    void Hide();
    UIElement CreateSettings(Action close);
    void OnSettingsToggled();
}

public sealed partial class MainView : UserControl
{
    private const int PreviewLimit = 20_000;
    private const int EditLimit = 200_000; // The text box gets slow after that.

    private static readonly FilterOption[] Filters =
    [
        new("All", null), new("Pinned", null, PinnedOnly: true), new("Text", ClipKind.Text), new("Code", ClipKind.Code), new("Links", ClipKind.Link),
        new("Images", ClipKind.Image), new("Colors", ClipKind.Color), new("Files", ClipKind.File),
    ];

    private readonly Dictionary<string, Task<PreviewImage?>> _icons = [];
    private readonly DispatcherQueueTimer _toastTimer;
    private Action? _undo;
    private AppSettings _settings = new();
    private RowStyle _style;
    private List<ClipItem> _all = [];
    private ObservableCollection<ClipItem> _visible = [];
    private ClipItem? _hovered;
    private IMainViewHost? _host;
    private ClipItem? _marked;
    private ClipItem? _shown;
    private CodeLanguage _shownLanguage;
    private bool _updating;
    private bool _restyleLater;
    private double _coverRatio;
    private int _filter;
    private Point _pointer;

    public MainView()
    {
        InitializeComponent();
        _style = new RowStyle(_settings, IsDark);
        _toastTimer = DispatcherQueue.CreateTimer();
        _toastTimer.Interval = TimeSpan.FromSeconds(5);
        _toastTimer.IsRepeating = false;
        _toastTimer.Tick += (_, _) => HideToast();
        SetFilter(0);
        EntryList.AddHandler(PointerMovedEvent, new PointerEventHandler(OnListPointerMoved), handledEventsToo: true);
        AutoHideScrollBar.Attach(EntryList);
        AutoHideScrollBar.Attach(TextPreviewScroller);
        AutoHideScrollBar.Attach(InfoScroller);
        // PreviewKeyDown sees keys before the search box does, so arrows and Enter always drive the list.
        Root.PreviewKeyDown += OnPreviewKeyDown;
        Root.ActualThemeChanged += (_, _) => { RestyleRows(); ThemeChanged?.Invoke(); };
    }

    public event Action? ThemeChanged;

    /// <summary>A chosen theme counts at once. Asking the view would give the old one until it has caught up.</summary>
    public bool IsDark => _settings.EffectiveTheme switch
    {
        AppTheme.Dark => true,
        AppTheme.Light => false,
        _ => Root.ActualTheme != ElementTheme.Light,
    };

    /// <summary>Settings or the editor are shown instead of the list.</summary>
    public bool PageOpen => PageHost.Visibility == Visibility.Visible;

    private EditView? OpenEditor => PageHost.Content as EditView;

    private ClipItem? Selected => EntryList.SelectedItem as ClipItem;

    public void Initialize(IMainViewHost host) => _host = host;

    /// <summary>Used when no acrylic or Mica is behind the view.</summary>
    /// <param name="rgb">Null for the color of the theme.</param>
    public void ShowSolidBackground(bool solid, uint? rgb = null)
    {
        SolidBackground.Visibility = solid && rgb is null ? Visibility.Visible : Visibility.Collapsed;
        ColorBackground.Visibility = solid && rgb is not null ? Visibility.Visible : Visibility.Collapsed;
        ColorBackground.Fill = rgb is { } color ? RowStyle.Solid(color) : null;
    }

    /// <summary>Applies the appearance settings.</summary>
    public void Apply(AppSettings settings)
    {
        _settings = settings;
        Root.RequestedTheme = settings.EffectiveTheme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ArrangePanes(settings);
        TextPreview.FontSize = Layouts.PreviewText(settings.PreviewText);
        TextPreview.TextWrapping = settings.WrapPreview ? TextWrapping.Wrap : TextWrapping.NoWrap;
        TextPreviewScroller.HorizontalScrollBarVisibility = settings.WrapPreview ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
        InfoScroller.Visibility = settings.ShowInformation ? Visibility.Visible : Visibility.Collapsed;
        RestyleRows();
    }

    private void ArrangePanes(AppSettings settings)
    {
        var left = settings.PreviewPlace == PreviewPlace.Left;
        var (list, preview) = Layouts.Shares(settings.ListWidth);
        var listWidth = new GridLength(list, GridUnitType.Star);
        var previewWidth = settings.ShowPreview ? new GridLength(preview, GridUnitType.Star) : new GridLength(0);
        (FirstColumn.Width, SecondColumn.Width) = left ? (previewWidth, listWidth) : (listWidth, previewWidth);
        Grid.SetColumn(EntryList, left ? 1 : 0);
        Grid.SetColumn(EmptyState, left ? 1 : 0);
        Grid.SetColumn(DetailBorder, left ? 0 : 1);
        Grid.SetColumn(DetailLayer, left ? 0 : 1);
        DetailLayer.Opacity = settings.Backdrop is BackdropStyle.AcrylicDark or BackdropStyle.MicaDark ? 0.3 : 1; // Otherwise it turns the dark ones gray.
        DetailBorder.BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        DetailBorder.Visibility = settings.ShowPreview ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RestyleRows()
    {
        // A hidden list does not lay out its rows. Settings change the look many times, and once is enough.
        if (_restyleLater = PageOpen) return;
        _style = new RowStyle(_settings, IsDark);
        _icons.Clear(); // Decoded for the old size.
        SetItems(_all.ConvertAll(i => i.Entry), keepScrollPosition: false); // Every row changes, so start over.
    }

    /// <summary>Replaces the list. Entries must already be sorted.</summary>
    public void SetEntries(List<ClipEntry> entries) => SetItems(entries, keepScrollPosition: true);

    private void SetItems(List<ClipEntry> entries, bool keepScrollPosition)
    {
        var known = _all.ToDictionary(i => i.Entry.Id);
        var tableChanged = false;
        _all = [.. entries.Select(e =>
        {
            if (!known.TryGetValue(e.Id, out var old)) return new ClipItem(e, _style);
            if (!ReferenceEquals(old.Style, _style) || !old.Shows(e)) return new ClipItem(e, _style); // Other look, or edited.
            tableChanged |= old.Refresh(e) && old == _shown;
            return old;
        })];
        ApplyFilter(keepScrollPosition);
        if (tableChanged && _shown is { } shown) ShowRows(shown, _shownLanguage);
    }

    /// <summary>Resets the view to "newest first, no filter" and focuses the search box.</summary>
    public void PrepareForShow()
    {
        if (OpenEditor is null) ClosePage(); // Text that is being written stays open until it is saved or cancelled.
        SetHovered(null);
        SearchBox.Text = "";
        _filter = 0;
        ShowFilter();
        HideToast();
        // "Today" may have become "Yesterday", and Windows may have another accent color.
        if (_settings.RowDetails || _settings.EffectColor == EffectColor.Accent) RestyleRows();
        else ApplyFilter();
        // The newest entry is what people usually want. Pinned entries sit above it.
        Select(IndexOf(i => !i.IsPinned) is var i and >= 0 ? i : 0);
    }

    public void FocusSearch()
    {
        if (OpenEditor is { } editor) editor.FocusEditor();
        else SearchBox.Focus(FocusState.Programmatic);
    }

    /// <summary>Shows something that needs attention until it is resolved. Null removes it.</summary>
    public void SetStatus(string? message)
    {
        StatusText.Text = message ?? "";
        StatusBar.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Shows a short message for a few seconds.</summary>
    /// <param name="undo">What the Undo button does. Without it there is no button.</param>
    public void ShowToast(string message, Action? undo = null)
    {
        _undo = undo;
        ToastText.Text = message;
        ToastButton.Visibility = undo is not null ? Visibility.Visible : Visibility.Collapsed;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _undo = null;
        Toast.Visibility = Visibility.Collapsed;
    }

    private bool Undo()
    {
        if (_undo is not { } undo) return _host?.UndoDelete() == true; // Still possible after the message is gone.
        HideToast();
        undo();
        return true;
    }

    public void ShowSettings()
    {
        if (OpenEditor is { HasChanges: true } editor) editor.FocusEditor(); // From the tray menu, while something is being written.
        else OpenPage(_host?.CreateSettings(ClosePage));
    }

    /// <summary>Opens the editor.</summary>
    /// <param name="entry">Null for a new item.</param>
    /// <param name="draft">Text to go on with.</param>
    public void ShowEditor(ClipEntry? entry, string? draft = null)
    {
        if (OpenEditor is { HasChanges: true } open) { open.FocusEditor(); return; }
        var editor = new EditView(entry, _settings, draft);
        editor.Save += SaveEditor;
        editor.Cancel += CancelEditor;
        HideToast();
        OpenPage(editor);
    }

    private void SaveEditor()
    {
        if (OpenEditor is not { CanSave: true } editor) return;
        var (entry, text) = (editor.Entry, editor.Text);
        ClosePage();
        _host?.SaveText(entry, text);
        if (entry is null)
        {
            SearchBox.Text = ""; // Shows the new item, whatever was filtered before.
            SetFilter(0);
        }
        Select(IndexOf(i => entry is null ? i.Entry.Content == text : i.Entry.Id == entry.Id));
    }

    private void CancelEditor()
    {
        if (OpenEditor is not { } editor) return;
        var (entry, text, changed) = (editor.Entry, editor.Text, editor.HasChanges && !string.IsNullOrWhiteSpace(editor.Text));
        ClosePage();
        if (changed) ShowToast("Changes discarded", () => ShowEditor(entry, text));
    }

    private void OpenPage(UIElement? page)
    {
        PageHost.Content = page;
        PageHost.Visibility = Visibility.Visible;
        HistoryPane.Visibility = Visibility.Collapsed;
        _host?.OnSettingsToggled();
    }

    private void ClosePage()
    {
        if (!PageOpen) return;
        PageHost.Content = null;
        PageHost.Visibility = Visibility.Collapsed;
        HistoryPane.Visibility = Visibility.Visible;
        _host?.OnSettingsToggled();
        if (_restyleLater) RestyleRows();
        FocusSearch();
    }

    // ---- List ----

    private void ApplyFilter(bool keepScrollPosition = false)
    {
        var selected = Selected?.Entry.Id;
        var oldIndex = EntryList.SelectedIndex;
        var query = SearchBox.Text.Trim();
        var filter = Filters[_filter];
        List<ClipItem> matches = [.. _all.Where(i => filter.Accepts(i.Entry) && Matches(i, query))];

        // A row that moves is taken out for a moment. Its details should not blink because of that.
        _updating = true;
        var pointerRowMoved = false;
        if (keepScrollPosition && _visible.Count > 0) RowList.Sync(_visible, matches, row => pointerRowMoved |= row == _hovered);
        else
        {
            EntryList.ItemsSource = _visible = new(matches);
            EntryList.UpdateLayout(); // ScrollIntoView works with the rows as laid out, which would still be the old ones.
        }

        if (_style.Numbers)
            for (var i = 0; i < _visible.Count; i++) _visible[i].Number = i < 9 ? (i + 1).ToString() : "";

        var index = IndexOf(i => i.Entry.Id == selected);
        index = index >= 0 ? index : query.Length > 0 ? 0 : Math.Clamp(oldIndex, 0, Math.Max(0, _visible.Count - 1));
        if (keepScrollPosition) EntryList.SelectedIndex = _visible.Count == 0 ? -1 : index;
        else Select(index);
        _updating = false;
        if (pointerRowMoved)
        {
            SetHovered(null);
            // Later, because a click on the row's own button still sends pointer events of the row that moved.
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, HoverWhatIsUnderThePointer);
        }

        EmptyState.Visibility = _visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = _all.Count == 0 ? "Nothing copied yet" : "No matching items";
        EmptyText.Text = _all.Count == 0 ? "Copy text, images or files in any app and they will show up here." : "Try another word or filter.";
        UpdateDetails();
    }

    private int IndexOf(Func<ClipItem, bool> match)
    {
        for (var i = 0; i < _visible.Count; i++)
            if (match(_visible[i])) return i;
        return -1;
    }

    private static bool Matches(ClipItem item, string query)
    {
        if (query.Length == 0) return true;
        var haystack = item.Entry.Kind == ClipKind.Image ? item.Title : item.Entry.Content;
        // Every word has to appear, in any order.
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!haystack.Contains(word, StringComparison.CurrentCultureIgnoreCase)
                && !item.Entry.Source.Contains(word, StringComparison.CurrentCultureIgnoreCase)) return false;
        }
        return true;
    }

    private void Select(int index)
    {
        if (_visible.Count == 0) return;
        index = Math.Clamp(index, 0, _visible.Count - 1);
        EntryList.SelectedIndex = index;
        EntryList.ScrollIntoView(_visible[index]);
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.Item is ClipItem { ThumbnailRequested: false, Style.Icons: RowIcons.Pictures } item) _ = LoadThumbnailAsync(item);
    }

    private async Task LoadThumbnailAsync(ClipItem item)
    {
        if (_host is null) return;
        item.ThumbnailRequested = true;
        if (item.Entry.Kind == ClipKind.Image)
        {
            item.Thumbnail = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelHeight = 40, UriSource = new Uri(_host.GetImagePath(item.Entry)) };
        }
        else if (WebsiteOf(item) is { } uri && await GetIconAsync(uri, (int)item.Style.IconSize) is var icon && _settings.WebsiteIcons)
        {
            if (icon.Source is null) item.Letter = LetterOf(uri);
            (item.IconPlate, item.IconPadding) = (icon.Plate, icon.Plate is null ? new Thickness() : new Thickness(2));
            item.Thumbnail = icon.Source;
        }
    }

    // ---- Websites ----

    private static Uri? WebsiteOf(ClipItem item) =>
        item.Entry.Kind == ClipKind.Link && ContentClassifier.TryGetLink(item.Entry.Content, out var uri) && uri.Scheme is "http" or "https" ? uri : null;

    private static string LetterOf(Uri uri)
    {
        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        return host.Length > 0 ? char.ToUpperInvariant(host[0]).ToString() : "?";
    }

    /// <summary>The icon, with a plate behind it where it needs one. Without an icon, the plate is for a letter.</summary>
    private async Task<(ImageSource? Source, Brush? Plate)> GetIconAsync(Uri uri, int size)
    {
        if (_host is not null && await _host.GetWebsiteIconAsync(uri) is { } icon)
        {
            var key = $"{icon.File}|{size}";
            if (!_icons.TryGetValue(key, out var loading)) _icons[key] = loading = PreviewImage.LoadAsync(icon.File, size);
            if (await loading is { } image)
                return (image.Source, icon.IsDark && IsDark ? RowStyle.Solid(0xF3F3F3) : icon.IsLight && !IsDark ? RowStyle.Solid(0x3A3A3A) : null);
        }
        return (null, RowStyle.Solid(LetterColors[uri.Host.Sum(c => c) % LetterColors.Length]));
    }

    private static readonly uint[] LetterColors = [0x4A7DBD, 0x8E63D6, 0x1F8E86, 0xB8602B, 0x2E8B57, 0xC2477F, 0x5B6B8C, 0xA8822A];

    // ---- Details ----

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetails();

    private void UpdateDetails()
    {
        if (_updating) return;
        if (_marked != Selected)
        {
            if (_marked is not null) _marked.IsSelected = false;
            _marked = Selected;
            if (_marked is not null) _marked.IsSelected = true;
        }
        if (ReferenceEquals(Selected, _shown)) return;
        _shown = Selected;
        DetailPane.Visibility = _shown is null ? Visibility.Collapsed : Visibility.Visible;
        ImagePreview.Source = CoverImage.Source = null; // Frees the memory of the last picture.
        CoverFrame.Visibility = Visibility.Collapsed;
        SharePane(tableFollows: false);
        if (_shown is not { } item || !_settings.ShowPreview) return;

        var entry = item.Entry;
        var website = WebsiteOf(item);
        ShowOnly(entry.Kind == ClipKind.Image ? ImagePreview : entry.Kind == ClipKind.Color ? ColorPreview : website is not null ? LinkCard : TextPreviewScroller);
        ColorPreview.Background = item.Swatch;
        ShowRows(item, item.Language);
        InfoScroller.ChangeView(null, 0, null, true);

        if (entry.Kind == ClipKind.Image && _host is not null) ShowImage(_host.GetImagePath(entry), entry.Width, entry.Height);
        else if (website is not null) _ = ShowWebsiteAsync(item, website);
        else if (entry.Kind != ClipKind.Color) ShowText(entry.Content, item.Language);
        if (entry.Kind == ClipKind.File && entry.FilePaths is [var file]) _ = ShowFileAsync(item, file);
    }

    private void ShowOnly(FrameworkElement preview)
    {
        foreach (var element in new FrameworkElement[] { TextPreviewScroller, ImagePreview, ColorPreview, LinkCard })
            element.Visibility = element == preview ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowRows(ClipItem item, CodeLanguage language)
    {
        _shownLanguage = language;
        InfoRows.ItemsSource = ClipDetails.Rows(item.Entry, item.PageTitle, language);
    }

    private void ShowText(string text, CodeLanguage language)
    {
        var code = language != CodeLanguage.None;
        TextPreview.FontFamily = code || _settings.MonospacePreview
            ? (FontFamily)Application.Current.Resources["KlipMonoFont"] : FontFamily.XamlAutoFontFamily;
        var shown = (text.Length <= PreviewLimit ? text : text[..PreviewLimit]).ReplaceLineEndings("\n");
        CodeColors.Show(TextPreview.Inlines, shown, language, IsDark);
        if (text.Length > PreviewLimit) TextPreview.Inlines.Add(new Run { Text = "\n\n[Preview shortened. Paste still inserts everything.]" });
        TextPreviewScroller.ChangeView(null, 0, null, true);
    }

    private void ShowImage(string file, int width, int height)
    {
        ImagePreview.Source = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = Math.Min(width, 550), UriSource = new Uri(file) };
        (ImagePreview.MaxWidth, ImagePreview.MaxHeight) = (width, height); // Never enlarge small images.
    }

    /// <summary>Shows what is inside a copied file, where that is quick and local.</summary>
    private async Task ShowFileAsync(ClipItem item, string file)
    {
        var (image, text) = await Task.Run(() => (FilePreview.IsImage(file), FilePreview.IsText(file)));
        if (image)
        {
            if (_host is null || await _host.GetImageSizeAsync(file) is not var (width, height) || _shown != item) return;
            ShowOnly(ImagePreview);
            ShowImage(file, width, height);
        }
        else if (text && await FilePreview.ReadTextAsync(file, PreviewLimit) is { Length: > 0 } content && _shown == item)
        {
            var language = LanguageDetector.FromExtension(Path.GetExtension(file));
            ShowText(content, language);
            ShowRows(item, language);
        }
    }

    private async Task ShowWebsiteAsync(ClipItem item, Uri uri)
    {
        LinkIconFrame.Visibility = Visibility.Collapsed;
        LinkText.Visibility = Visibility.Visible;
        LinkHost.Text = uri.Host;
        LinkTitle.Text = item.PageTitle ?? item.Entry.Content.Trim();
        LinkDescription.Text = "";

        if (_settings.WebsiteIcons)
        {
            var (icon, plate) = await GetIconAsync(uri, 20);
            if (_shown != item) return;
            LinkIcon.Source = icon;
            LinkIcon.Margin = new Thickness(icon is not null && plate is not null ? 2 : 0);
            LinkIconPlate.Background = plate;
            LinkLetter.Text = icon is null ? LetterOf(uri) : "";
            LinkIconFrame.Visibility = Visibility.Visible;
        }

        if (!_settings.WebsitePreviews || _host is null) return;
        await Task.Delay(120); // Nothing is loaded for entries that are only passed with the arrow keys.
        if (_shown != item || await _host.GetWebsitePageAsync(uri) is not { } page || _shown != item) return;
        if (page.Title is { } title)
        {
            item.PageTitle = LinkTitle.Text = title;
            ShowRows(item, CodeLanguage.None);
        }
        LinkDescription.Text = page.Description ?? "";
        if (page.CoverFile is null || await PreviewImage.LoadAsync(page.CoverFile, 600) is not { } cover || _shown != item) return;
        CoverImage.Source = cover.Source;
        _coverRatio = cover.Ratio;
        CoverFrame.Visibility = Visibility.Visible;
        LayOutCover();
    }

    /// <summary>
    /// Gives the cover its natural height at full width. The website's text goes below it where there is room,
    /// otherwise the table follows directly.
    /// </summary>
    private void LayOutCover()
    {
        var (width, height) = (DetailPane.ActualWidth, DetailPane.ActualHeight - (_settings.ShowInformation ? InfoPanel.ActualHeight + 1 : 0));
        if (LinkCard.Visibility == Visibility.Collapsed || CoverFrame.Visibility == Visibility.Collapsed || width <= 0 || height <= 0) return;
        const double textRoom = 84, tallest = 1.4; // Taller pictures, such as logos, are shown whole and centered instead.
        var natural = width / Math.Max(_coverRatio, tallest);
        var hasRoom = height - natural >= textRoom;
        CoverFrame.Height = Math.Min(natural, Math.Max(height, 100));
        CoverImage.Stretch = _coverRatio >= tallest && natural / CoverFrame.Height <= 1.25 ? Stretch.UniformToFill : Stretch.Uniform;
        LinkText.Visibility = hasRoom ? Visibility.Visible : Visibility.Collapsed;
        SharePane(tableFollows: !hasRoom && height > natural);
    }

    private void SharePane(bool tableFollows)
    {
        PreviewRow.Height = tableFollows ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        InfoRow.Height = tableFollows ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }

    private void OnInfoSizeChanged(object sender, SizeChangedEventArgs e) => LayOutCover();

    /// <summary>The table gets the height it needs, as long as some of the preview stays visible.</summary>
    private void OnDetailSizeChanged(object sender, SizeChangedEventArgs e)
    {
        InfoScroller.MaxHeight = Math.Max(120, e.NewSize.Height - 100);
        LayOutCover();
    }

    // ---- Search and filter ----

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
        if (SearchBox.Text.Length > 0) Select(0);
    }

    private void SetFilter(int index)
    {
        _filter = index;
        ShowFilter();
        if (_host is null) return; // Raised once while the view is being created.
        ApplyFilter();
        Select(0);
    }

    /// <summary>The button is only an icon, so an active filter shows as the icon of its type in the accent color.</summary>
    private void ShowFilter()
    {
        var filter = Filters[_filter];
        ActiveFilterIcon.Glyph = filter.Glyph;
        FilterIcon.Visibility = _filter == 0 ? Visibility.Visible : Visibility.Collapsed;
        ActiveFilterIcon.Visibility = _filter == 0 ? Visibility.Collapsed : Visibility.Visible;
        var name = _filter == 0 ? "Filter by type" : $"Showing only {filter.Name.ToLowerInvariant()}";
        AutomationProperties.SetName(FilterButton, name);
        ToolTipService.SetToolTip(FilterButton, name + " (Ctrl+Tab)");
    }

    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        for (var i = 0; i < Filters.Length; i++)
        {
            var (index, filter) = (i, Filters[i]);
            var count = _all.Count(item => filter.Accepts(item.Entry));
            var item = new RadioMenuFlyoutItem
            {
                Text = filter.Name, Icon = new FontIcon { Glyph = filter.Glyph }, GroupName = "Filter", IsChecked = i == _filter,
                KeyboardAcceleratorTextOverride = count.ToString("N0"),
            };
            item.Click += (_, _) => SetFilter(index);
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) => FocusSearch();
        menu.ShowAt(FilterButton, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
    }

    // ---- Keys and clicks ----

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (OpenEditor is not null)
        {
            // Everything else belongs to the text box.
            var withCtrl = IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Menu); // AltGr is Ctrl+Alt.
            if (e.Key == VirtualKey.Escape) CancelEditor();
            else if (withCtrl && e.Key is VirtualKey.S or VirtualKey.Enter) SaveEditor();
            else return;
            e.Handled = true;
            return;
        }
        if (PageOpen)
        {
            // Esc in an open dropdown only closes the dropdown.
            if (e.Key == VirtualKey.Escape && e.OriginalSource is not (FrameworkElement { Name: "KlipHotkeyBox" } or ComboBoxItem or ComboBox { IsDropDownOpen: true }))
            {
                ClosePage();
                e.Handled = true;
            }
            return;
        }

        var ctrl = IsDown(VirtualKey.Control);
        var shift = IsDown(VirtualKey.Shift);
        if (IsDown(VirtualKey.Menu)) return;
        var focused = FocusManager.GetFocusedElement(XamlRoot);
        var onButton = focused is ButtonBase;
        var entry = Selected?.Entry;

        switch (e.Key)
        {
            case VirtualKey.Escape when SearchBox.Text.Length > 0: SearchBox.Text = ""; break;
            case VirtualKey.Escape: _host?.Hide(); break;
            case VirtualKey.Down when !shift: Select(EntryList.SelectedIndex + 1); break;
            case VirtualKey.Up when !shift: Select(EntryList.SelectedIndex - 1); break;
            case VirtualKey.PageDown: Select(EntryList.SelectedIndex + 6); break;
            case VirtualKey.PageUp: Select(EntryList.SelectedIndex - 6); break;
            case VirtualKey.Tab when ctrl: SetFilter((_filter + (shift ? -1 : 1) + Filters.Length) % Filters.Length); break;
            case VirtualKey.Enter when ctrl && entry is not null: _host?.Copy(entry); break;
            case VirtualKey.Enter when !onButton && entry is not null: _host?.Paste(entry); break;
            case VirtualKey.K when ctrl: ShowActions(EntryList.ContainerFromItem(Selected) as FrameworkElement ?? EntryList, null); break;
            case >= VirtualKey.Number1 and <= VirtualKey.Number9 when ctrl && e.Key - VirtualKey.Number1 is var n && n < _visible.Count: _host?.Paste(_visible[n].Entry); break;
            case VirtualKey.Z when ctrl && Undo(): break;
            case VirtualKey.P when ctrl && entry is not null: _host?.SetPinned(entry, !entry.Pinned); break;
            case VirtualKey.D when ctrl && entry is not null: _host?.Delete(entry); break;
            case VirtualKey.E when ctrl && entry is not null && CanEdit(entry): ShowEditor(entry); break;
            case VirtualKey.N when ctrl: ShowEditor(null); break;
            case VirtualKey.O when ctrl && entry is not null && CanOpen(entry): _host?.Open(entry); break;
            case VirtualKey.C when ctrl && entry is not null && SearchBox.SelectionLength == 0 && TextPreview.SelectedText.Length == 0: _host?.Copy(entry); break;
            case (VirtualKey)188 when ctrl: ShowSettings(); break;
            default: return;
        }
        e.Handled = true;
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void OnListDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (!_settings.SingleClickPaste && !IsInButton(e.OriginalSource) && ItemAt(e.OriginalSource) is not null) PasteSelected();
    }

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (_settings.SingleClickPaste && e.ClickedItem is ClipItem item) _host?.Paste(item.Entry);
    }

    /// <summary>Two quick clicks on a row's Delete button are not a double-click on the row.</summary>
    private bool IsInButton(object source)
    {
        for (var e = source as DependencyObject; e is not null && e != EntryList; e = VisualTreeHelper.GetParent(e))
            if (e is ButtonBase) return true;
        return false;
    }

    private void PasteSelected()
    {
        if (Selected is { } item) _host?.Paste(item.Entry);
    }

    private void OnListRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is not { } item) return;
        EntryList.SelectedItem = item;
        ShowActions(EntryList, e.GetPosition(EntryList));
        e.Handled = true;
    }

    private static ClipItem? ItemAt(object source) =>
        (source as FrameworkElement)?.DataContext as ClipItem ?? (source as ContentControl)?.Content as ClipItem;

    private void OnSettingsClick(object sender, RoutedEventArgs e) => ShowSettings();

    // ---- Row buttons ----

    private void OnRowEntered(object sender, PointerRoutedEventArgs e) => SetHovered(((ItemRow)sender).Item);

    private void OnListPointerMoved(object sender, PointerRoutedEventArgs e) => _pointer = e.GetCurrentPoint(EntryList).Position;

    /// <summary>Rows moved below a pointer that did not, which raises no event.</summary>
    private void HoverWhatIsUnderThePointer()
    {
        EntryList.UpdateLayout();
        SetHovered(_visible.FirstOrDefault(i => EntryList.ContainerFromItem(i) is FrameworkElement row
            && new Rect(0, 0, row.ActualWidth, row.ActualHeight).Contains(EntryList.TransformToVisual(row).TransformPoint(_pointer))));
    }

    private void OnRowExited(object sender, PointerRoutedEventArgs e)
    {
        if (((ItemRow)sender).Item == _hovered) SetHovered(null);
    }

    private void SetHovered(ClipItem? item)
    {
        if (_hovered is not null) _hovered.IsHovered = false;
        _hovered = item;
        if (item is not null) item.IsHovered = true;
    }

    private void OnRowPin(object sender, RoutedEventArgs e)
    {
        if (((ItemRow)sender).Item is { } item) _host?.SetPinned(item.Entry, !item.IsPinned);
    }

    private void OnRowDelete(object sender, RoutedEventArgs e)
    {
        if (((ItemRow)sender).Item is { } item) _host?.Delete(item.Entry);
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        Undo();
        FocusSearch();
    }

    // ---- Actions menu ----

    private static bool CanOpen(ClipEntry entry) => entry.Kind is ClipKind.Link or ClipKind.File or ClipKind.Image;

    private static bool CanEdit(ClipEntry entry) => entry.Kind is not (ClipKind.Image or ClipKind.File) && entry.Content.Length <= EditLimit;

    /// <summary>"System" stands for an unknown app, and "Klip" for items written here.</summary>
    private static bool CanIgnore(ClipEntry entry) => entry.Source is not ("System" or "Klip" or "");

    private void ShowActions(FrameworkElement anchor, Point? position)
    {
        if (Selected?.Entry is not { } entry || _host is not { } host) return;
        var menu = new MenuFlyout();
        Add("Paste", "\uE77F", "Enter", () => host.Paste(entry));
        AddTransforms();
        Add("Copy", "\uE8C8", "Ctrl+Enter", () => host.Copy(entry));
        if (CanOpen(entry))
            Add(entry.Kind == ClipKind.Link ? "Open link" : entry.Kind == ClipKind.Image ? "Open image" : "Show in folder", "\uE8A7", "Ctrl+O", () => host.Open(entry));
        if (CanEdit(entry)) Add("Edit", "\uE70F", "Ctrl+E", () => ShowEditor(entry));
        Add("New item", "\uE710", "Ctrl+N", () => ShowEditor(null));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(entry.Pinned ? "Unpin" : "Pin to top", entry.Pinned ? "\uE77A" : "\uE718", "Ctrl+P", () => host.SetPinned(entry, !entry.Pinned));
        Add("Delete", "\uE74D", "Ctrl+D", () => host.Delete(entry));
        if (CanIgnore(entry)) Add($"Stop saving from {entry.Source}", "\uE8F8", "", () => host.IgnoreApp(entry.Source));

        if (position is { } p) menu.ShowAt(anchor, new FlyoutShowOptions { Position = p });
        else menu.ShowAt(anchor, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });

        void AddTransforms()
        {
            var transforms = TextTransforms.For(entry, Selected.PageTitle);
            if (transforms.Count == 0) return;
            var sub = new MenuFlyoutSubItem { Text = "Paste as", Icon = new FontIcon { Glyph = "\uE8AB" } };
            foreach (var transform in transforms)
            {
                var item = new MenuFlyoutItem { Text = transform.Name };
                item.Click += (_, _) => host.PasteText(entry, transform.Apply());
                sub.Items.Add(item);
            }
            menu.Items.Add(sub);
        }

        void Add(string text, string glyph, string keys, Action action)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, KeyboardAcceleratorTextOverride = keys };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }
}
