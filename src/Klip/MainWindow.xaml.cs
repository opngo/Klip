using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using DevWinUI;
using Klip.Core;
using Klip.Native;
using Klip.Services;
using Klip.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using static Klip.Native.NativeMethods;

namespace Klip;

/// <summary>
/// The popup window. It lives for the whole session, hidden most of the time, and connects
/// the clipboard, the history and the view.
/// </summary>
public sealed partial class MainWindow : Window, IMainViewHost, ISettingsHost
{
    private readonly nint _hwnd;
    private readonly string _settingsFile = Path.Combine(Log.DataFolder, "settings.json");
    private readonly HistoryStore _store;
    private readonly WebsiteService _websites = new(Path.Combine(Log.DataFolder, "icons"));
    private readonly Dictionary<string, Task<WebsiteIcon>> _icons = [];
    private readonly MessageWindow _messages = new();
    private readonly SystemTrayIcon _tray;
    private readonly DispatcherQueueTimer _captureTimer;

    private nint _previousWindow;
    private int _busyRetries;
    private bool _capturing;
    private bool _captureAgain;
    private bool _paused;
    private bool _hotkeySuspended;
    private bool _quitting;
    private (ClipEntry Entry, byte[]? Image)? _deleted;
    private KlipBackdrop? _backdrop;
    private uint _accent;

    public MainWindow()
    {
        InitializeComponent();
        Settings = AppSettings.Load(_settingsFile);
        _store = new HistoryStore(Log.DataFolder);
        _store.RemoveOrphanImages();
        _store.Trim(Settings.MaxItems);
        TrimByAge();
        _websites.UseIconService = Settings.IconService;
        _ = Task.Run(_websites.RemoveOldPages);

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ConfigureWindow();

        View.Initialize(this);
        View.ThemeChanged += UpdateBackdrop;
        ShowAppearance();
        RefreshView();

        // Many apps update the clipboard several times per copy. Wait until it settles.
        _captureTimer = DispatcherQueue.CreateTimer();
        _captureTimer.IsRepeating = false;
        _captureTimer.Interval = TimeSpan.FromMilliseconds(80);
        _captureTimer.Tick += (_, _) => _ = CaptureAsync();
        _messages.ClipboardChanged += () => { _busyRetries = 0; _captureTimer.Start(); };
        _messages.HotkeyPressed += Toggle;
        WinVWorks = _messages.SetWinV(Settings.WinV);
        ApplyHotkey();

        _tray = new SystemTrayIcon(1, Path.Combine(AppContext.BaseDirectory, "Assets", "Klip.ico"), "Klip");
        _tray.LeftClick += (_, _) => ShowPopup();
        _tray.RightClick += (_, e) => e.Flyout = CreateTrayMenu();
        _tray.IsVisible = true;

        Activated += OnActivated;
        AppWindow.Closing += (_, e) => { if (!_quitting) { e.Cancel = true; Hide(); } }; // Alt+F4 only hides Klip.
    }

    public AppSettings Settings { get; }

    public string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    // ---- Window ----

    private void ConfigureWindow()
    {
        AppWindow.IsShownInSwitchers = false;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Klip.ico"));
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);
    }

    private void ShowAppearance()
    {
        View.Apply(Settings);
        UpdateBackdrop();
        if (AppWindow.IsVisible) ResizeInPlace();
    }

    private void UpdateBackdrop()
    {
        _accent = RowStyle.WindowsAccent;
        // Only another kind of background needs a new one. Everything else changes without a flash.
        if (_backdrop?.TryChange(Settings, _accent, View.IsDark) != true)
            SystemBackdrop = _backdrop = KlipBackdrop.Create(Settings, _accent, View.IsDark);
        var colored = Settings.BackdropTint != BackdropTint.None && !Microsoft.UI.System.ThemeSettings.CreateForWindowId(AppWindow.Id).HighContrast;
        View.ShowSolidBackground(_backdrop is null, colored ? BackdropColors.Solid(BackdropStyle.Solid, Settings, _accent, View.IsDark) : null);
        UpdateFrame();
    }

    /// <summary>Corners and border are drawn by Windows 11. Windows 10 ignores both.</summary>
    private void UpdateFrame()
    {
        const int darkFrame = 20, cornerPreference = 33, borderColor = 34;
        Set(darkFrame, View.IsDark ? 1 : 0);
        Set(cornerPreference, Settings.WindowCorners switch { WindowCorners.Square => 1, WindowCorners.Small => 3, _ => 2 });
        Set(borderColor, Settings.WindowBorder switch
        {
            WindowBorder.None => -2,
            WindowBorder.Accent => (int)((_accent & 255) << 16 | _accent & 0xFF00 | _accent >> 16), // Windows wants blue first.
            _ => -1,
        });

        void Set(int attribute, int value) => DwmSetWindowAttribute(_hwnd, attribute, ref value, sizeof(int));
    }

    public void ShowPopup()
    {
        var foreground = GetForegroundWindow();
        if (foreground != _hwnd) _previousWindow = foreground;

        if (RowStyle.WindowsAccent != _accent) ShowAppearance(); // Changed in Windows since the last time.
        PlaceOnCurrentScreen();
        if (TrimByAge() > 0) RefreshView();
        View.PrepareForShow();
        AllowTakingFocus();
        AppWindow.Show();
        Activate();
        SetForegroundWindow(_hwnd);
        View.FocusSearch();
    }

    public void Hide()
    {
        AppWindow.Hide();
        _deleted = null; // Deleted means deleted once Klip is closed.
    }

    private void Toggle()
    {
        if (AppWindow.IsVisible) Hide();
        else ShowPopup();
    }

    /// <summary>
    /// Windows only lets an app take focus after it received or sent the latest input. Win+V reaches Klip
    /// through a hook, which does not count, so an empty mouse event is sent. PowerToys does the same.
    /// </summary>
    private static void AllowTakingFocus()
    {
        INPUT[] nothing = [new() { type = 0 }];
        _ = SendInput(1, nothing, Marshal.SizeOf<INPUT>());
    }

    private void PlaceOnCurrentScreen()
    {
        GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        const uint nearest = 2;
        var scale = GetDpiForMonitor(MonitorFromPoint(cursor, nearest), 0, out var dpi, out _) == 0 ? dpi / 96d : 1;

        // Moving to a monitor with another DPI makes Windows rescale the window, so move first and size after.
        AppWindow.Move(new PointInt32(area.X + area.Width / 4, area.Y + area.Height / 4));
        Resize(area, scale);
        var size = AppWindow.Size;
        var margin = (int)(12 * scale);
        MoveInside(area, Settings.PopupPlace switch
        {
            PopupPlace.Pointer => new PointInt32(cursor.X, cursor.Y),
            PopupPlace.BottomRight => new PointInt32(area.X + area.Width - size.Width - margin, area.Y + area.Height - size.Height - margin),
            PopupPlace.Top => new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + margin),
            PopupPlace.Bottom => new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + area.Height - size.Height - margin),
            _ => new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2),
        });
    }

    /// <summary>Applies a changed size while Klip is open, around the same center.</summary>
    private void ResizeInPlace()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var (position, before) = (AppWindow.Position, AppWindow.Size);
        Resize(area, GetDpiForWindow(_hwnd) / 96d);
        var after = AppWindow.Size;
        MoveInside(area, new PointInt32(position.X + (before.Width - after.Width) / 2, position.Y + (before.Height - after.Height) / 2));
    }

    private void Resize(RectInt32 area, double scale)
    {
        var (width, height) = Layouts.Popup(Settings.PopupSize, Settings.ShowPreview || View.PageOpen); // Settings and the editor need the full width.
        AppWindow.ResizeClient(new SizeInt32(
            Math.Min((int)Math.Round(width * scale), area.Width - 32),
            Math.Min((int)Math.Round(height * scale), area.Height - 32)));
    }

    private void MoveInside(RectInt32 area, PointInt32 corner)
    {
        var size = AppWindow.Size;
        AppWindow.Move(new PointInt32(
            Math.Clamp(corner.X, area.X, Math.Max(area.X, area.X + area.Width - size.Width)),
            Math.Clamp(corner.Y, area.Y, Math.Max(area.Y, area.Y + area.Height - size.Height))));
    }

    public void OnSettingsToggled()
    {
        if (AppWindow.IsVisible && !Settings.ShowPreview) ResizeInPlace();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated) Hide(); // Clicking elsewhere dismisses the popup.
        else View.FocusSearch();
    }

    // ---- Capture ----

    private async Task CaptureAsync()
    {
        if (_paused) return;
        if (_capturing) { _captureAgain = true; return; }
        _capturing = true;
        try
        {
            var data = ClipboardAccess.Read(_messages.Handle);
            if (data.Status == ReadStatus.Busy)
            {
                if (_busyRetries++ < 10) _captureTimer.Start();
                return;
            }
            var kind = data.Files is not null ? ClipKind.File : data.Text is not null ? ClipKind.Text : ClipKind.Image;
            if (data.Status == ReadStatus.Ok && Settings.Saves(kind, data.Source) && await CreateEntryAsync(data) is { } entry)
            {
                _store.Save(entry);
                _store.Trim(Settings.MaxItems);
                TrimByAge();
                RefreshView();
            }
        }
        catch (Exception ex) { Log.Error("Could not capture the clipboard", ex); }
        finally
        {
            _capturing = false;
            if (_captureAgain) { _captureAgain = false; _captureTimer.Start(); }
        }
    }

    private async Task<ClipEntry?> CreateEntryAsync(ClipboardData data)
    {
        if (data.Files is { } files)
        {
            var paths = string.Join('\n', files);
            return new ClipEntry
            {
                Kind = ClipKind.File, Content = paths, Hash = HistoryStore.HashOf(ClipKind.File, paths),
                Source = data.Source, ByteSize = await Task.Run(() => TotalSize(files)),
            };
        }
        if (data.Text is { } text)
        {
            return await Task.Run(() =>
            {
                var kind = ContentClassifier.Classify(text);
                return new ClipEntry
                {
                    Kind = kind, Content = text, Hash = HistoryStore.HashOf(kind, text),
                    Source = data.Source, ByteSize = Encoding.UTF8.GetByteCount(text),
                };
            });
        }

        return await Task.Run(async () =>
        {
            if ((data.Png ?? (data.Dib is { } dib ? await ImageCodec.DibToPngAsync(dib) : null)) is not { } png) return null;
            var (width, height) = await ImageCodec.MeasureAsync(png);
            var hash = HistoryStore.HashOf(ClipKind.Image, png);
            var name = hash[4..36] + ".png";
            var path = Path.Combine(_store.ImagesFolder, name);
            if (!File.Exists(path)) await File.WriteAllBytesAsync(path, png);
            return new ClipEntry
            {
                Kind = ClipKind.Image, Content = name, Hash = hash, Source = data.Source,
                Width = width, Height = height, ByteSize = png.Length,
            };
        });
    }

    private static long TotalSize(string[] files)
    {
        long total = 0;
        foreach (var file in files)
        {
            try { if (new FileInfo(file) is { Exists: true } info) total += info.Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return total;
    }

    // ---- IMainViewHost ----

    public string GetImagePath(ClipEntry entry) => _store.ImagePath(entry);

    public async Task<WebsiteIcon?> GetWebsiteIconAsync(Uri uri)
    {
        if (!Settings.WebsiteIcons || await _websites.GetIconAsync(uri) is not { } file) return null;
        if (!_icons.TryGetValue(file, out var task)) _icons[file] = task = Task.Run(() => LookAtIconAsync(file));
        return await task;

        static async Task<WebsiteIcon> LookAtIconAsync(string file)
        {
            var (dark, light) = await ImageCodec.GetToneAsync(file);
            return new(file, dark, light);
        }
    }

    public Task<SitePage?> GetWebsitePageAsync(Uri uri) =>
        Settings.WebsitePreviews ? _websites.GetPageAsync(uri) : Task.FromResult<SitePage?>(null);

    public async Task<(int Width, int Height)?> GetImageSizeAsync(string file)
    {
        try { return await Task.Run(async () => await ImageCodec.MeasureAsync(await File.ReadAllBytesAsync(file))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { return null; }
    }

    public async void Paste(ClipEntry entry)
    {
        try
        {
            if (await PutOnClipboardAsync(entry)) await PasteIntoPreviousAsync();
        }
        catch (Exception ex) { Log.Error("Could not paste", ex); }
    }

    public async void PasteText(ClipEntry entry, string text)
    {
        try
        {
            if (Written(ClipboardAccess.WriteText(_messages.Handle, text), entry)) await PasteIntoPreviousAsync();
        }
        catch (Exception ex) { Log.Error("Could not paste", ex); }
    }

    private Task PasteIntoPreviousAsync()
    {
        var target = _previousWindow;
        Hide();
        return PasteService.PasteIntoAsync(target); // If the target is gone, the entry is still on the clipboard.
    }

    public async void Copy(ClipEntry entry)
    {
        try
        {
            if (await PutOnClipboardAsync(entry)) Hide();
        }
        catch (Exception ex) { Log.Error("Could not copy", ex); }
    }

    private async Task<bool> PutOnClipboardAsync(ClipEntry entry)
    {
        var self = _messages.Handle;
        bool ok;
        switch (entry.Kind)
        {
            case ClipKind.Image:
                var path = _store.ImagePath(entry);
                if (!File.Exists(path)) { View.ShowToast("This image no longer exists"); return false; }
                var png = await File.ReadAllBytesAsync(path);
                var dib = await Task.Run(() => ImageCodec.PngToDibAsync(png));
                ok = ClipboardAccess.WriteImage(self, png, dib);
                break;
            case ClipKind.File:
                if (!entry.FilePaths.Any(Path.Exists)) { View.ShowToast("These files were moved or deleted"); return false; }
                ok = ClipboardAccess.WriteFiles(self, entry.FilePaths);
                break;
            default:
                ok = ClipboardAccess.WriteText(self, entry.Content);
                break;
        }
        return Written(ok, entry);
    }

    private bool Written(bool ok, ClipEntry entry)
    {
        if (!ok) { View.ShowToast("Another app is using the clipboard. Try again."); return false; }
        if (Settings.MoveUsedToTop) _store.Touch(entry);
        RefreshView();
        return true;
    }

    public void SetPinned(ClipEntry entry, bool pinned)
    {
        _store.SetPinned(entry, pinned);
        RefreshView();
    }

    public void Delete(ClipEntry entry)
    {
        byte[]? image = null;
        try { if (entry.Kind == ClipKind.Image) image = File.ReadAllBytes(_store.ImagePath(entry)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _store.Delete(entry);
        RefreshView();
        var canUndo = entry.Kind != ClipKind.Image || image is not null;
        _deleted = canUndo ? (entry, image) : null;
        View.ShowToast("Item deleted", canUndo ? () => UndoDelete() : null);
    }

    public void SaveText(ClipEntry? entry, string text)
    {
        if (entry is not null) _store.Edit(entry, text);
        else
        {
            var kind = ContentClassifier.Classify(text);
            _store.Save(new ClipEntry { Kind = kind, Content = text, Hash = HistoryStore.HashOf(kind, text), Source = "Klip", ByteSize = Encoding.UTF8.GetByteCount(text) });
            _store.Trim(Settings.MaxItems);
        }
        RefreshView();
    }

    public void IgnoreApp(string app)
    {
        SetIgnored(app, true);
        View.ShowToast($"Klip no longer saves from {app}", () => SetIgnored(app, false));
    }

    public bool UndoDelete()
    {
        if (_deleted is not var (entry, image)) return false;
        _deleted = null;
        try { if (image is not null) File.WriteAllBytes(_store.ImagePath(entry), image); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            View.ShowToast("Could not restore this image");
            return true;
        }
        _store.Restore(entry);
        RefreshView();
        return true;
    }

    public async void Open(ClipEntry entry)
    {
        try
        {
            if (entry.Kind == ClipKind.Link && ContentClassifier.TryGetLink(entry.Content, out var uri)) await Windows.System.Launcher.LaunchUriAsync(uri);
            else if (entry.Kind == ClipKind.Image) Process.Start(new ProcessStartInfo(_store.ImagePath(entry)) { UseShellExecute = true });
            else if (entry.Kind == ClipKind.File) Process.Start("explorer.exe", $"/select,\"{entry.FilePaths[0]}\"");
            Hide();
        }
        catch (Exception ex)
        {
            Log.Error("Could not open the entry", ex);
            View.ShowToast("Could not open this entry");
        }
    }

    public UIElement CreateSettings(Action close) => new SettingsView(this, close);

    private void RefreshView()
    {
        View.SetEntries(_store.LoadAll());
        UpdateStatus();
    }

    private void UpdateStatus() => View.SetStatus(
        _paused ? "Klip is paused and does not save what you copy." : HotkeyWorks || (Settings.WinV && WinVWorks) ? null : "Shortcut in use by another app. Choose a new one in Settings.");

    // ---- ISettingsHost ----

    public bool HotkeyWorks { get; private set; } = true;

    public bool WinVWorks { get; private set; } = true;

    public bool MicaSupported => Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported();

    public List<string> KnownApps =>
        [.. _store.LoadAll().Select(e => e.Source).Where(s => s is not ("System" or "Klip" or "")).Concat(Settings.IgnoredApps)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    public void SetIgnored(string app, bool ignored)
    {
        Settings.IgnoredApps.RemoveAll(a => a.Equals(app, StringComparison.OrdinalIgnoreCase));
        if (ignored) Settings.IgnoredApps.Add(app);
        SaveSettings();
    }

    public void ReopenSettings() => View.ShowSettings();

    public void ApplyAppearance()
    {
        SaveSettings();
        ShowAppearance();
    }

    public bool SetWinV(bool enabled)
    {
        Settings.WinV = enabled;
        SaveSettings();
        WinVWorks = _messages.SetWinV(enabled);
        UpdateStatus();
        return WinVWorks;
    }

    public bool StartWithWindows
    {
        get => StartupService.IsEnabled;
        set => StartupService.Set(value);
    }

    public bool SetHotkey(int key, int modifiers)
    {
        Settings.HotkeyKey = key;
        Settings.HotkeyModifiers = modifiers;
        SaveSettings();
        ApplyHotkey();
        if (_hotkeySuspended) _messages.ClearHotkey(); // Only a test while the box still has focus.
        return HotkeyWorks;
    }

    public void PauseHotkey(bool pause)
    {
        _hotkeySuspended = pause;
        if (pause) _messages.ClearHotkey();
        else ApplyHotkey();
    }

    private void ApplyHotkey()
    {
        HotkeyWorks = _messages.SetHotkey(Settings.HotkeyKey, Settings.HotkeyModifiers);
        UpdateStatus();
    }

    public void SetMaxItems(int count)
    {
        Settings.MaxItems = count;
        SaveSettings();
        _store.Trim(count);
        RefreshView();
    }

    public void SetMaxDays(int days)
    {
        Settings.MaxDays = days;
        SaveSettings();
        if (TrimByAge() > 0) RefreshView();
    }

    private int TrimByAge() => Settings.MaxDays > 0 ? _store.TrimOlderThan(DateTimeOffset.Now.AddDays(-Settings.MaxDays)) : 0;

    public void ApplyWebsites()
    {
        SaveSettings();
        _websites.UseIconService = Settings.IconService;
        if (!Settings.WebsitePreviews) _websites.Clear(icons: false);
        View.Apply(Settings); // Rows ask for their icons again.
    }

    public void ClearHistory()
    {
        _store.ClearUnpinned();
        _deleted = null;
        _websites.Clear(icons: true); // Their file names tell which websites were copied.
        _icons.Clear();
        RefreshView();
    }

    public void SaveSettings()
    {
        try { Settings.Save(_settingsFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Could not save settings", ex); }
    }

    // ---- Tray ----

    private MenuFlyout CreateTrayMenu()
    {
        var menu = new MenuFlyout();
        Add("Open Klip", "\uE8A7", ShowPopup);
        Add("New item", "\uE710", () => { ShowPopup(); View.ShowEditor(null); });
        Add("Settings", "\uE713", () => { ShowPopup(); View.ShowSettings(); });
        Add(_paused ? "Resume capturing" : "Pause capturing", _paused ? "\uE768" : "\uE769", () =>
        {
            _paused = !_paused;
            _tray.Tooltip = _paused ? "Klip (paused)" : "Klip";
            UpdateStatus();
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Quit", "\uE7E8", Quit);
        return menu;

        void Add(string text, string glyph, Action action)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            // Let the menu close first. It takes focus with it, which would hide the popup again.
            item.Click += (_, _) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => action());
            menu.Items.Add(item);
        }
    }

    private void Quit()
    {
        _quitting = true;
        _tray.Dispose();
        _messages.Dispose();
        _websites.Dispose();
        _store.Dispose();
        Application.Current.Exit();
    }
}
