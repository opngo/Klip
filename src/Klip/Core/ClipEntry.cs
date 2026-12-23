namespace Klip.Core;

public enum ClipKind { Text, Code, Link, Image, Color, File }

/// <summary>One item in the clipboard history, as stored on disk.</summary>
public sealed class ClipEntry
{
    public long Id { get; set; }
    public ClipKind Kind { get; set; }

    /// <summary>Text for textual kinds, newline-separated paths for files, image file name for images.</summary>
    public string Content { get; set; } = "";

    public string Hash { get; set; } = "";
    public string Source { get; set; } = "System";
    public int Width { get; set; }
    public int Height { get; set; }
    public long ByteSize { get; set; }
    public DateTimeOffset CopiedAt { get; set; } = DateTimeOffset.Now;
    public int CopyCount { get; set; } = 1;
    public bool Pinned { get; set; }

    public string[] FilePaths => Kind == ClipKind.File
        ? Content.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        : [];
}
