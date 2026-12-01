using System.Text.Json;

namespace PPlusTracklistEditor.Core.Library;

/// <summary>
/// What the app keeps about a library song: the title and notes the user wrote (artist, remix info, where it came from...),
/// and the stage Volume suggested from its loudness when it was made in the Loop Maker (used when adding it to a stage).
/// </summary>
public sealed record SongDetails(string? Title, string? Notes, byte? SuggestedVolume = null);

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

    /// <summary>Saves a song's title and notes (blank = none). Anything else kept about the song stays.</summary>
    public void Set(string songPath, string? title, string? notes)
    {
        title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Store(songPath, All.TryGetValue(songPath, out var old) ? new SongDetails(title, notes, old.SuggestedVolume) : new SongDetails(title, notes));
    }

    /// <summary>Remembers the stage Volume suggested for a song (null forgets it). The title and notes stay.</summary>
    public void SetSuggestedVolume(string songPath, byte? volume)
    {
        var old = Get(songPath);
        Store(songPath, new SongDetails(old?.Title, old?.Notes, volume));
    }

    private void Store(string songPath, SongDetails details)
    {
        if (details is { Title: null, Notes: null, SuggestedVolume: null }) All.Remove(songPath);
        else All[songPath] = details;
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
