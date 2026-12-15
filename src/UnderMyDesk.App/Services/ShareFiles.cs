using System.IO;

namespace UnderMyDesk.App.Services;

/// <summary>The temporary files that Share hands to the Windows share sheet.</summary>
static class ShareFiles
{
    static string DefaultRoot => Path.Combine(Path.GetTempPath(), "UnderMyDesk", "share");

    /// <summary>
    /// Writes <paramref name="png"/> as <paramref name="fileName"/> in a new folder under <paramref name="root"/>
    /// (%TEMP%\UnderMyDesk\share when null) and returns its path. An app that got an earlier picture may still have
    /// it open, so each share gets its own folder. Earlier folders are deleted when nothing holds them any more.
    /// </summary>
    public static string Write(byte[] png, string fileName, string? root = null)
    {
        root ??= DefaultRoot;
        if (Directory.Exists(root))
        {
            foreach (var old in Directory.EnumerateDirectories(root))
            {
                try
                {
                    Directory.Delete(old, true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, png);
        return path;
    }
}
