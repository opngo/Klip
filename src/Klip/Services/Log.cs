using Klip.Core;

namespace Klip.Services;

internal static class Log
{
    public static string DataFolder { get; } =
        DataLocation.Find(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    public static string FilePath { get; } = Path.Combine(DataFolder, "klip.log");

    /// <summary>Never writes clipboard contents, only what went wrong.</summary>
    public static void Error(string what, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1_000_000) File.Delete(FilePath);
            File.AppendAllText(FilePath, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}  {what}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
    }
}
