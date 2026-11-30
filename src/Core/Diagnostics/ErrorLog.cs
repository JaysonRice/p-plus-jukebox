using System.Runtime.InteropServices;
using System.Text;

namespace PPlusTracklistEditor.Core.Diagnostics;

/// <summary>
/// "P+ Jukebox errors.txt": the details of unexpected errors (time, app and Windows version, what failed and where),
/// newest at the bottom, so a user can attach one file to a bug report. Capped at about <see cref="MaxBytes"/>: when it
/// grows past that, the oldest entries are dropped. Writing it never throws; a log that can't be written is skipped.
/// </summary>
public static class ErrorLog
{
    public const string FileName = "P+ Jukebox errors.txt";
    public const int MaxBytes = 1024 * 1024;

    /// <summary>Appends one entry and returns the file's path, or null if it couldn't be written.</summary>
    public static string? Write(string folder, Exception error, string appVersion, string? context = null, DateTime? now = null)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);
            var entry = new StringBuilder()
                .AppendLine($"===== {(now ?? DateTime.Now):yyyy-MM-dd HH:mm:ss} =====")
                .AppendLine($"P+ Jukebox {appVersion} on {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), {RuntimeInformation.FrameworkDescription}");
            if (context is not null) entry.AppendLine($"While: {context}");
            entry.AppendLine(error.ToString())   // type, message, stack trace, and every inner exception
                 .AppendLine();
            File.AppendAllText(path, entry.ToString(), Encoding.UTF8);
            Trim(path);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Keeps the newest whole entries that fit in half the cap, so trimming doesn't happen on every write.</summary>
    private static void Trim(string path)
    {
        if (new FileInfo(path).Length <= MaxBytes) return;
        string text = File.ReadAllText(path, Encoding.UTF8);
        int keepFrom = text.Length - MaxBytes / 2;
        int entryStart = text.IndexOf("===== ", Math.Max(0, keepFrom), StringComparison.Ordinal);
        File.WriteAllText(path, entryStart < 0 ? "" : text[entryStart..], Encoding.UTF8);
    }
}
