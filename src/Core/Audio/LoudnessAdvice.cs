namespace PPlusTracklistEditor.Core.Audio;

/// <summary>
/// Suggests a stage Volume so a new song plays about as loud as the Project+ songs do. Worked out by measuring Project+'s own
/// songs against the Volume its authors gave them (2026-11-30, 516 stock stage entries): loud songs have a low Volume and
/// quiet songs a high one, in almost exactly the proportion a gain would give (a drop of 1 dB in the song is offset by a
/// raise of about 1.16 dB in Volume). Treating Volume as a gain (Volume / 100), the stock songs end up near -13.8 LUFS
/// (80% of them within -16.3 to -12.0). Stock Volumes run from 35 to 125.
/// This is a guess to start from, so the Volume stays editable on every stage entry.
/// </summary>
public static class LoudnessAdvice
{
    /// <summary>How loud the typical stock song is on its own (median of the stock songs).</summary>
    public const double TypicalSongLufs = -10.8;

    /// <summary>The loudness stock songs have once their Volume is applied (as a gain of Volume/100).</summary>
    public const double TargetLufs = -13.8;

    public const int MinVolume = 35, MaxVolume = 125;

    /// <summary>The Volume (rounded to 5, within the range stock songs use) that puts a song of this loudness at the target.</summary>
    public static byte SuggestedVolume(double lufs)
    {
        double volume = 100 * Math.Pow(10, (TargetLufs - lufs) / 20);
        return (byte)Math.Clamp((int)(Math.Round(volume / 5) * 5), MinVolume, MaxVolume);
    }

    /// <summary>True when the suggestion had to be limited to the range stock songs use (the song is unusually loud or quiet).</summary>
    public static bool IsAtLimit(double lufs) => SuggestedVolume(lufs) is MinVolume or MaxVolume;

    /// <summary>"About 2 dB louder than a typical Project+ song", for showing to people.</summary>
    public static string Compare(double lufs)
    {
        double diff = lufs - TypicalSongLufs;
        if (Math.Abs(diff) < 1) return "about as loud as a typical Project+ song";
        return $"about {Math.Abs(diff):0} dB {(diff > 0 ? "louder" : "quieter")} than a typical Project+ song";
    }
}
