using System.Runtime.InteropServices;
using static Klip.Native.NativeMethods;

namespace Klip.Native;

/// <summary>
/// Takes over Win+V while Klip runs. Explorer owns that shortcut, so RegisterHotKey refuses it. A
/// keyboard hook sees the key first and needs no change to Windows: quitting Klip gives Win+V back.
/// It only looks for this one combination and never stores or forwards any other key.
/// </summary>
internal sealed class WinVHook : IDisposable
{
    private const int VK_V = 0x56, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    private readonly nint _window;
    private readonly uint _message;
    private readonly HookProc _proc; // Keeps the delegate alive while Windows holds a pointer to it.
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private bool _holding;

    public bool IsActive { get; private set; }

    /// <param name="window">Receives <paramref name="message"/> each time Win+V is pressed.</param>
    public WinVHook(nint window, uint message)
    {
        (_window, _message) = (window, message);
        _proc = OnKey;
        // Its own thread: Windows holds back every key press until the hook answers, and the UI thread can be busy.
        _thread = new Thread(Run) { IsBackground = true, Name = "Win+V" };
        _thread.Start();
        _ready.Wait();
    }

    public void Dispose()
    {
        if (IsActive) PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        _thread.Join(1000);
        _ready.Dispose();
    }

    private void Run()
    {
        const int keyboardLowLevel = 13;
        _threadId = GetCurrentThreadId();
        var hook = SetWindowsHookExW(keyboardLowLevel, _proc, GetModuleHandleW(null), 0);
        PeekMessageW(out _, 0, 0, 0, 0); // Creates the message queue, so Dispose can always reach this thread.
        IsActive = hook != 0;
        _ready.Set();
        if (hook == 0) return;
        while (GetMessageW(out _, 0, 0, 0) > 0) { }
        UnhookWindowsHookEx(hook);
    }

    private nint OnKey(int code, nint wParam, nint lParam)
    {
        if (code == 0 && Marshal.ReadInt32(lParam) == VK_V) // The key code is the first field of KBDLLHOOKSTRUCT.
        {
            const int keyDown = 0x100, sysKeyDown = 0x104;
            if (wParam is keyDown or sysKeyDown)
            {
                if (_holding) return 1; // Key repeat
                if ((IsDown(VK_LWIN) || IsDown(VK_RWIN)) && !IsDown(VK_CONTROL) && !IsDown(VK_MENU) && !IsDown(VK_SHIFT))
                {
                    _holding = true;
                    // Windows never sees the V. Without another key in between, letting go of Win would open Start.
                    SendUnassignedKey();
                    PostMessageW(_window, _message, 0, 0);
                    return 1;
                }
            }
            else if (_holding)
            {
                _holding = false;
                return 1;
            }
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

    private static void SendUnassignedKey()
    {
        const ushort unassigned = 0xE8;
        const uint keyUp = 2;
        INPUT[] inputs =
        [
            new() { type = 1, u = new() { ki = new() { wVk = unassigned } } },
            new() { type = 1, u = new() { ki = new() { wVk = unassigned, dwFlags = keyUp } } },
        ];
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}
