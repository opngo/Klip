using System.ComponentModel;
using System.Runtime.InteropServices;
using static Klip.Native.NativeMethods;

namespace Klip.Native;

/// <summary>Invisible window that receives clipboard and hotkey notifications on the UI thread.</summary>
internal sealed class MessageWindow : IDisposable
{
    private const int HotkeyId = 1;
    private const uint WinVMessage = WM_APP + 1;
    private readonly WndProc _proc; // Keeps the delegate alive while Windows holds a pointer to it.
    private bool _hotkeyRegistered;
    private WinVHook? _winV;

    public nint Handle { get; }

    public event Action? ClipboardChanged;
    public event Action? HotkeyPressed;

    public MessageWindow()
    {
        _proc = HandleMessage;
        var instance = GetModuleHandleW(null);
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            hInstance = instance,
            lpszClassName = "Klip.MessageWindow",
        };
        if (RegisterClassExW(ref wc) == 0) throw new Win32Exception();
        Handle = CreateWindowExW(0, wc.lpszClassName, null, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, instance, 0);
        if (Handle == 0) throw new Win32Exception();
        if (!AddClipboardFormatListener(Handle)) throw new Win32Exception();
    }

    /// <param name="modifiers">Windows.System.VirtualKeyModifiers flags.</param>
    /// <returns>False when another app already owns the shortcut.</returns>
    public bool SetHotkey(int key, int modifiers)
    {
        ClearHotkey();
        if (key == 0) return true;
        // VirtualKeyModifiers: Control=1, Menu=2, Shift=4, Windows=8. RegisterHotKey swaps the first two.
        var mods = (uint)((modifiers & 12) | ((modifiers & 1) << 1) | ((modifiers & 2) >> 1));
        return _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, mods | MOD_NOREPEAT, (uint)key);
    }

    public void ClearHotkey()
    {
        if (_hotkeyRegistered) UnregisterHotKey(Handle, HotkeyId);
        _hotkeyRegistered = false;
    }

    /// <returns>False when Windows refused the keyboard hook.</returns>
    public bool SetWinV(bool enabled)
    {
        if (enabled) return (_winV ??= new WinVHook(Handle, WinVMessage)).IsActive;
        _winV?.Dispose();
        _winV = null;
        return true;
    }

    public void Dispose()
    {
        SetWinV(false);
        ClearHotkey();
        RemoveClipboardFormatListener(Handle);
        DestroyWindow(Handle);
    }

    private nint HandleMessage(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_CLIPBOARDUPDATE:
                ClipboardChanged?.Invoke();
                return 0;
            case WM_HOTKEY:
            case WinVMessage:
                HotkeyPressed?.Invoke();
                return 0;
            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }
}
