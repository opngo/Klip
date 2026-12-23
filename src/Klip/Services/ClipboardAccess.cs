using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Klip.Native;
using static Klip.Native.NativeMethods;

namespace Klip.Services;

internal enum ReadStatus { Ok, Busy, Ignored }

/// <summary>Raw clipboard contents. At most one of the data members is set.</summary>
internal sealed record ClipboardData(ReadStatus Status, string Source = "System")
{
    public string? Text { get; init; }
    public string[]? Files { get; init; }
    public byte[]? Png { get; init; }
    public byte[]? Dib { get; init; }
}

/// <summary>Reads and writes the Windows clipboard through Win32, which works while Klip is in the background.</summary>
internal static class ClipboardAccess
{
    private const uint GMEM_MOVEABLE = 2;
    private static readonly uint PngFormat = RegisterClipboardFormatW("PNG");
    private static readonly uint DropEffectFormat = RegisterClipboardFormatW("Preferred DropEffect");
    private static readonly uint HistoryFormat = RegisterClipboardFormatW("CanIncludeInClipboardHistory");

    // Password managers set these to keep secrets out of clipboard managers.
    private static readonly uint[] PrivateFormats =
    [
        RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"),
        RegisterClipboardFormatW("Clipboard Viewer Ignore"),
    ];

    public static ClipboardData Read(nint self)
    {
        if (GetClipboardOwner() == self) return new(ReadStatus.Ignored); // Klip wrote this itself.
        var source = SourceName();
        if (!OpenClipboard(self)) return new(ReadStatus.Busy);
        try
        {
            if (PrivateFormats.Any(IsClipboardFormatAvailable)) return new(ReadStatus.Ignored);
            if (IsClipboardFormatAvailable(HistoryFormat) && ReadBytes(HistoryFormat) is { Length: >= 4 } flag && BitConverter.ToInt32(flag) == 0)
                return new(ReadStatus.Ignored);

            if (IsClipboardFormatAvailable(CF_HDROP) && ReadFiles() is { Length: > 0 } files)
                return new(ReadStatus.Ok, source) { Files = files };
            if (IsClipboardFormatAvailable(CF_UNICODETEXT) && ReadText() is { } text && !string.IsNullOrWhiteSpace(text))
                return new(ReadStatus.Ok, source) { Text = text };
            if (IsClipboardFormatAvailable(PngFormat) && ReadBytes(PngFormat) is { Length: > 8 } png)
                return new(ReadStatus.Ok, source) { Png = png };
            if (IsClipboardFormatAvailable(CF_DIB) && ReadBytes(CF_DIB) is { Length: > 40 } dib)
                return new(ReadStatus.Ok, source) { Dib = dib };
            return new(ReadStatus.Ignored);
        }
        finally { CloseClipboard(); }
    }

    public static bool WriteText(nint self, string text) =>
        Write(self, (CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")));

    public static bool WriteImage(nint self, byte[] png, byte[] dib) =>
        Write(self, (PngFormat, png), (CF_DIB, dib));

    public static bool WriteFiles(nint self, string[] paths)
    {
        // DROPFILES header (20 bytes, fWide = 1), then a double-null-terminated UTF-16 list.
        var list = Encoding.Unicode.GetBytes(string.Join('\0', paths) + "\0\0");
        var data = new byte[20 + list.Length];
        BitConverter.TryWriteBytes(data.AsSpan(0), 20);
        BitConverter.TryWriteBytes(data.AsSpan(16), 1);
        list.CopyTo(data, 20);
        const int copy = 1;
        return Write(self, (CF_HDROP, data), (DropEffectFormat, BitConverter.GetBytes(copy)));
    }

    private static bool Write(nint self, params (uint Format, byte[] Data)[] items)
    {
        var open = false;
        for (var attempt = 0; attempt < 10 && !(open = OpenClipboard(self)); attempt++) Thread.Sleep(15);
        if (!open) return false;
        try
        {
            if (!EmptyClipboard()) return false;
            var ok = true;
            foreach (var (format, data) in items)
            {
                var handle = GlobalAlloc(GMEM_MOVEABLE, (nuint)data.Length);
                if (handle == 0) return false;
                var pointer = GlobalLock(handle);
                Marshal.Copy(data, 0, pointer, data.Length);
                GlobalUnlock(handle);
                if (SetClipboardData(format, handle) != 0) continue; // The system owns the memory now.
                GlobalFree(handle);
                ok = false;
            }
            return ok;
        }
        finally { CloseClipboard(); }
    }

    private static byte[]? ReadBytes(uint format)
    {
        var handle = GetClipboardData(format);
        if (handle == 0) return null;
        var pointer = GlobalLock(handle);
        if (pointer == 0) return null;
        try
        {
            var size = (long)GlobalSize(handle);
            if (size is <= 0 or > int.MaxValue) return null;
            var data = new byte[size];
            Marshal.Copy(pointer, data, 0, data.Length);
            return data;
        }
        finally { GlobalUnlock(handle); }
    }

    private static string? ReadText()
    {
        if (ReadBytes(CF_UNICODETEXT) is not { } data) return null;
        var text = MemoryMarshal.Cast<byte, char>(data.AsSpan());
        var end = text.IndexOf('\0');
        return new string(end >= 0 ? text[..end] : text);
    }

    private static unsafe string[] ReadFiles()
    {
        var drop = GetClipboardData(CF_HDROP);
        if (drop == 0) return [];
        var files = new string[DragQueryFileW(drop, uint.MaxValue, null, 0)];
        for (uint i = 0; i < files.Length; i++)
        {
            var length = DragQueryFileW(drop, i, null, 0);
            var buffer = new char[length + 1];
            fixed (char* p = buffer) DragQueryFileW(drop, i, p, length + 1);
            files[i] = new string(buffer, 0, (int)length);
        }
        return files;
    }

    /// <summary>Friendly name of the app that owns the clipboard, such as "Google Chrome".</summary>
    private static unsafe string SourceName()
    {
        const string fallback = "System";
        const uint queryLimited = 0x1000;
        var owner = GetClipboardOwner();
        if (owner == 0) owner = GetForegroundWindow();
        if (owner == 0) return fallback;
        GetWindowThreadProcessId(owner, out var pid);
        var process = OpenProcess(queryLimited, false, pid);
        if (process == 0) return fallback;
        try
        {
            var size = 1024u;
            var buffer = stackalloc char[(int)size];
            if (!QueryFullProcessImageNameW(process, 0, buffer, ref size)) return fallback;
            var path = new string(buffer, 0, (int)size);
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.Equals("svchost", StringComparison.OrdinalIgnoreCase)) return fallback;
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            return string.IsNullOrEmpty(description) ? name : description;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return fallback; }
        finally { CloseHandle(process); }
    }
}
