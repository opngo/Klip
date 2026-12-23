using System.Text;
using FileAttributes = System.IO.FileAttributes;

namespace Klip.Core;

/// <summary>Decides which copied files can be shown in the preview, and reads them.</summary>
public static class FilePreview
{
    private const long MaxImage = 40_000_000;
    private static readonly string[] Images = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff", ".svg"];
    private static readonly string[] Texts = [".txt", ".log", ".csv", ".tsv", ".srt", ".gitignore", ".env"];

    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path).ToLowerInvariant()) && IsLocal(path, MaxImage);

    public static bool IsText(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return (Texts.Contains(extension) || LanguageDetector.FromExtension(extension) != CodeLanguage.None) && IsLocal(path, long.MaxValue);
    }

    /// <summary>The start of a text file, or null when it is not text after all.</summary>
    public static async Task<string?> ReadTextAsync(string path, int limit)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
            var buffer = new char[limit + 1];
            var count = await reader.ReadBlockAsync(buffer).ConfigureAwait(false);
            return buffer.AsSpan(0, count).Contains('\0') ? null : new string(buffer, 0, count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Selecting an entry must not wait for a server or download a file that is only in the cloud.</summary>
    private static bool IsLocal(string path, long maxSize)
    {
        const FileAttributes recallOnOpen = (FileAttributes)0x40000, recallOnRead = (FileAttributes)0x400000;
        try
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            if (OperatingSystem.IsWindows() && new DriveInfo(path).DriveType == DriveType.Network) return false;
            var info = new FileInfo(path);
            return info.Exists && info.Length <= maxSize && (info.Attributes & (FileAttributes.Offline | recallOnOpen | recallOnRead)) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
}
