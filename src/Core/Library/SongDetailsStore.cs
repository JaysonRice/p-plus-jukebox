using System.Text.Json;

namespace PPlusTracklistEditor.Core.Library;

/// <summary>What the user wrote about a song: a title to show in the app, and notes (artist, remix info, where it came from...).</summary>
public sealed record SongDetails(string? Title, string? Notes);

/// <summary>
/// The user's own titles and notes for library songs, kept in one small file next to the library. Only for showing and
/// finding songs in the app: it never changes a song file or a tracklist, and Sync ignores it. Songs are keyed by their
/// song path ("Series/Name").
/// </summary>
public sealed class SongDetailsStore(string file)
{
    private Dictionary<string, SongDetails>? _all;

    private Dictionary<string, SongDetails> All => _all ??= Load();

    private Dictionary<string, SongDetails> Load()
    {
        var map = new Dictionary<string, SongDetails>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(file)) return map;
        try
        {
            var read = JsonSerializer.Deserialize<Dictionary<string, SongDetails>>(File.ReadAllText(file));
            if (read is not null) foreach (var (path, d) in read) map[path] = d;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // A damaged notes file must never stop the app: start empty (the old file is kept as .bad).
            try { File.Move(file, file + ".bad", overwrite: true); } catch (IOException) { }
        }
        return map;
    }

    public SongDetails? Get(string songPath) => All.TryGetValue(songPath, out var d) ? d : null;

    /// <summary>Saves a song's details. Blank title and notes remove the entry.</summary>
    public void Set(string songPath, string? title, string? notes)
    {
        title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (title is null && notes is null) All.Remove(songPath);
        else All[songPath] = new SongDetails(title, notes);
        Save();
    }

    public void Remove(string songPath)
    {
        if (All.Remove(songPath)) Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(All, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, file, overwrite: true);
    }
}
