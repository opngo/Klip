using System.Runtime.InteropServices;
using static Klip.Native.NativeMethods;

namespace Klip.Services;

/// <summary>Returns focus to the app the user came from and sends Ctrl+V.</summary>
internal static class PasteService
{
    private const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_V = 0x56;

    public static async Task<bool> PasteIntoAsync(nint target)
    {
        if (target == 0 || !IsWindow(target)) return false;
        SetForegroundWindow(target);
        for (var i = 0; i < 25 && GetForegroundWindow() != target; i++) await Task.Delay(20);
        if (GetForegroundWindow() != target) return false;
        await Task.Delay(40); // Lets the app move focus back to its text field.

        var inputs = new List<INPUT>();
        foreach (var key in new[] { VK_SHIFT, VK_MENU, VK_LWIN, VK_RWIN })
            if (GetAsyncKeyState(key) < 0) inputs.Add(Key(key, up: true)); // A held modifier would change the shortcut.
        inputs.Add(Key(VK_CONTROL));
        inputs.Add(Key(VK_V));
        inputs.Add(Key(VK_V, up: true));
        inputs.Add(Key(VK_CONTROL, up: true));
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>()) == inputs.Count;
    }

    private static INPUT Key(ushort vk, bool up = false) => new()
    {
        type = 1,
        u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 2u : 0u } },
    };
}
