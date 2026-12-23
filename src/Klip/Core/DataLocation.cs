namespace Klip.Core;

/// <summary>Where history and settings are kept.</summary>
public static class DataLocation
{
    /// <summary>The portable download has a file with this name next to Klip.exe. The installer does not.</summary>
    public const string PortableMarker = "portable.txt";

    /// <summary>
    /// Portable: "Data" next to Klip.exe, so it moves along with the folder. Otherwise, and when that
    /// folder cannot be written to, the user's local application data.
    /// </summary>
    public static string Find(string appFolder, string localAppData)
    {
        var usual = Path.Combine(localAppData, "Klip");
        if (!File.Exists(Path.Combine(appFolder, PortableMarker))) return usual;
        var portable = Path.Combine(appFolder, "Data");
        return CanWrite(portable) ? portable : usual;
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, Path.GetRandomFileName());
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
