using PPlusTracklistEditor.Core.Audio;
using Xunit.Abstractions;

namespace PPlusTracklistEditor.Core.Tests;

public class LoudnessTests(ITestOutputHelper output)
{
    private static PcmAudio Sine(double hz, double amplitude, int seconds, int rate, int channels)
    {
        var samples = new short[rate * seconds];
        for (int i = 0; i < samples.Length; i++) samples[i] = (short)Math.Round(Math.Sin(2 * Math.PI * hz * i / rate) * amplitude * 32767);
        return new PcmAudio(Enumerable.Range(0, channels).Select(_ => (short[])samples.Clone()).ToArray(), rate);
    }

    [Theory]
    [InlineData(48000)]
    [InlineData(32000)]
    public void AFullScaleStereoSineIsAboutZeroLufs(int rate)
    {
        // BS.1770: a 997 Hz full-scale sine on one channel reads -3.01 LUFS, so the same on both channels reads 0.
        double lufs = Loudness.Integrated(Sine(997, 1.0, 5, rate, 2))!.Value;
        Assert.InRange(lufs, -0.15, 0.15);
    }

    [Fact]
    public void HalvingTheLevelLowersItBySixDecibels()
    {
        double full = Loudness.Integrated(Sine(997, 0.8, 5, 32000, 2))!.Value;
        double half = Loudness.Integrated(Sine(997, 0.4, 5, 32000, 2))!.Value;
        Assert.InRange(full - half, 5.95, 6.1);
    }

    [Fact]
    public void SilenceHasNoLoudness() => Assert.Null(Loudness.Integrated(Sine(997, 0, 2, 32000, 2)));

    [Fact]
    public void ASongThatIsTooShortHasNoLoudness() => Assert.Null(Loudness.Integrated(Sine(997, 0.5, 0, 32000, 1)));

    [Fact]
    public void ARealBrstmReadsInASaneRange()
    {
        // Only runs where a Project+ folder exists (same rule as the other real-file tests).
        string sound = RealData.BuildSound;
        string? file = Directory.Exists(sound) ? Directory.EnumerateFiles(sound, "*.brstm", SearchOption.AllDirectories).FirstOrDefault() : null;
        if (file is null) { output.WriteLine("skipped: no Project+ sound folder"); return; }
        double? lufs = Loudness.Integrated(BrstmFile.Decode(file).Audio);
        output.WriteLine($"{Path.GetFileName(file)}: {lufs:F1} LUFS");
        Assert.InRange(lufs!.Value, -45, 0);
    }
}

public class LoudnessAdviceTests
{
    [Theory]
    [InlineData(-10.8, 70)]    // a typical stock song: stock median Volume is about 73
    [InlineData(-13.8, 100)]
    [InlineData(-7.8, 50)]     // loud: turned down
    [InlineData(-30.0, 125)]   // very quiet: limited to the stock maximum
    [InlineData(0.0, 35)]      // very loud: limited to the stock minimum
    public void SuggestedVolumeFollowsLoudness(double lufs, int expected) => Assert.Equal(expected, LoudnessAdvice.SuggestedVolume(lufs));

    [Fact]
    public void LimitsAreReported()
    {
        Assert.True(LoudnessAdvice.IsAtLimit(-30));
        Assert.False(LoudnessAdvice.IsAtLimit(-10.8));
    }

    [Theory]
    [InlineData(-10.5, "about as loud as a typical Project+ song")]
    [InlineData(-8.0, "about 3 dB louder than a typical Project+ song")]
    [InlineData(-16.0, "about 5 dB quieter than a typical Project+ song")]
    public void CompareUsesPlainWords(double lufs, string expected) => Assert.Equal(expected, LoudnessAdvice.Compare(lufs));
}
