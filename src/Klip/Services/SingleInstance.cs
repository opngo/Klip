using Klip.Native;

namespace Klip.Services;

/// <summary>Allows one Klip per user session. Starting it again shows the running one.</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _show;
    private RegisteredWaitHandle? _wait;

    public bool IsFirst { get; }

    public SingleInstance()
    {
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Klip.Show", out var created);
        IsFirst = created;
    }

    public void ShowRunningInstance()
    {
        NativeMethods.AllowSetForegroundWindow(-1); // Lets the other process take focus.
        _show.Set();
    }

    public void OnShowRequested(Action action) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _show.Dispose();
    }
}
