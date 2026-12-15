using System.IO;

namespace UnderMyDesk.App.Services;

/// <summary>The temporary files that Share hands to the Windows share sheet.</summary>
static class ShareFiles
{
    static string DefaultRoot => Path.Combine(Path.GetTempPath(), "UnderMyDesk", "share");

    // A share sheet reads the file some time after it opens, so a folder this young may still be in use.
    static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Writes <paramref name="png"/> as <paramref name="fileName"/> in a new folder under <paramref name="root"/>
    /// (%TEMP%\UnderMyDesk\share when null) and returns its path. An app that got an earlier picture may still have
    /// it open, so each share gets its own folder. Folders older than ten minutes are deleted when nothing holds them.
    /// </summary>
    public static string Write(byte[] png, string fileName, string? root = null)
    {
        root ??= DefaultRoot;
        if (Directory.Exists(root))
        {
            var cutoff = DateTime.UtcNow - KeepFor;
            foreach (var old in Directory.EnumerateDirectories(root).Where(d => Directory.GetCreationTimeUtc(d) < cutoff))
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
