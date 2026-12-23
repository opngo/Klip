using Klip.Services;
using Microsoft.UI.Xaml;

namespace Klip;

public partial class App : Application
{
    private readonly SingleInstance _instance;
    private readonly bool _background;
    private MainWindow? _window;

    internal App(SingleInstance instance, bool background)
    {
        _instance = instance;
        _background = background;
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error("Unhandled exception", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { _window = new MainWindow(); }
        catch (Exception ex)
        {
            Program.ReportStartupFailure(ex); // Without this Klip would disappear without a word.
            Environment.Exit(1);
            return;
        }
        var queue = _window.DispatcherQueue;
        _instance.OnShowRequested(() => queue.TryEnqueue(_window.ShowPopup));
        if (!_background) _window.ShowPopup();
    }
}
