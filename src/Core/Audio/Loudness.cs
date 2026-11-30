namespace PPlusTracklistEditor.Core.Audio;

/// <summary>
/// How loud a song sounds, in LUFS (Loudness Units relative to Full Scale), measured the way broadcast standards do
/// (ITU-R BS.1770 / EBU R128): the audio is first filtered to match how ears hear (quiet very low and very high
/// notes count for less), then the average power is taken over short overlapping 0.4 s blocks, and blocks that are
/// near-silent (or far quieter than the rest of the song) are ignored, so a song with a quiet intro isn't judged "quiet".
/// Peak level can't do this: a quiet song with one loud drum hit has a high peak.
/// </summary>
public static class Loudness
{
    private const double BlockSeconds = 0.4, StepSeconds = 0.1;
    private const double AbsoluteGate = -70.0, RelativeGate = -10.0;

    /// <summary>The song's integrated loudness in LUFS (about -14 is loud pop, -23 is a quiet broadcast), or null if it's silent.</summary>
    public static double? Integrated(PcmAudio audio)
    {
        int rate = audio.SampleRate;
        int block = (int)Math.Round(BlockSeconds * rate), step = (int)Math.Round(StepSeconds * rate);
        int length = audio.Length;
        if (length < block) return null;

        // Filtered, squared samples summed over the channels (left and right both count fully).
        var power = new double[length];
        foreach (short[] channel in audio.Channels)
        {
            var filtered = KWeight(channel, rate);
            for (int i = 0; i < length; i++) power[i] += filtered[i] * filtered[i];
        }

        // Prefix sums: the power of any block is then two lookups.
        var prefix = new double[length + 1];
        for (int i = 0; i < length; i++) prefix[i + 1] = prefix[i] + power[i];

        var blocks = new List<double>();    // mean power per block
        for (int start = 0; start + block <= length; start += step)
            blocks.Add((prefix[start + block] - prefix[start]) / block);

        static double ToLufs(double meanPower) => -0.691 + 10 * Math.Log10(meanPower);
        var loud = blocks.Where(p => p > 0 && ToLufs(p) > AbsoluteGate).ToList();
        if (loud.Count == 0) return null;
        double relativeThreshold = ToLufs(loud.Average()) + RelativeGate;
        var kept = loud.Where(p => ToLufs(p) > relativeThreshold).ToList();
        return kept.Count == 0 ? null : ToLufs(kept.Average());
    }

    /// <summary>The two "K-weighting" filters: a boost above ~1.7 kHz (head and ear shape), then a cut below ~38 Hz.</summary>
    private static double[] KWeight(short[] samples, int rate)
    {
        // Coefficients worked out for any sample rate from the standard's analog description (BS.1770 gives them only for 48 kHz).
        double k1 = Math.Tan(Math.PI * 1681.9744509555319 / rate);
        const double q1 = 0.7071752369554193, gain = 3.99984385397;
        double vh = Math.Pow(10, gain / 20), vb = Math.Pow(vh, 0.4996667741545416);
        double a0 = 1 + k1 / q1 + k1 * k1;
        double[] b1c = [(vh + vb * k1 / q1 + k1 * k1) / a0, 2 * (k1 * k1 - vh) / a0, (vh - vb * k1 / q1 + k1 * k1) / a0];
        double[] a1c = [1, 2 * (k1 * k1 - 1) / a0, (1 - k1 / q1 + k1 * k1) / a0];

        double k2 = Math.Tan(Math.PI * 38.13547087613982 / rate);
        const double q2 = 0.5003270373253953;
        double[] b2c = [1, -2, 1];
        double[] a2c = [1, 2 * (k2 * k2 - 1) / (1 + k2 / q2 + k2 * k2), (1 - k2 / q2 + k2 * k2) / (1 + k2 / q2 + k2 * k2)];

        var x = new double[samples.Length];
        for (int i = 0; i < x.Length; i++) x[i] = samples[i] / 32768.0;
        return Biquad(Biquad(x, b1c, a1c), b2c, a2c);
    }

    private static double[] Biquad(double[] x, double[] b, double[] a)
    {
        var y = new double[x.Length];
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double v = b[0] * x[i] + b[1] * x1 + b[2] * x2 - a[1] * y1 - a[2] * y2;
            x2 = x1; x1 = x[i]; y2 = y1; y1 = v;
            y[i] = v;
        }
        return y;
    }
}
