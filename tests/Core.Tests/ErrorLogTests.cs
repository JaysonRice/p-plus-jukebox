using PPlusTracklistEditor.Core.Diagnostics;

namespace PPlusTracklistEditor.Core.Tests;

public class ErrorLogTests
{
    private static Exception Thrown()
    {
        try { throw new InvalidOperationException("outer", new FormatException("the real cause")); }
        catch (Exception e) { return e; }
    }

    [Fact]
    public void Write_AppendsTheDetails_ForABugReport()
    {
        using var t = new TempSetup();
        string? path = ErrorLog.Write(t.Root, Thrown(), "1.2.3", "saving a stage", new DateTime(2026, 11, 30, 9, 5, 0));
        ErrorLog.Write(t.Root, new IOException("second"), "1.2.3");

        Assert.Equal(Path.Combine(t.Root, ErrorLog.FileName), path);
        string text = File.ReadAllText(path!);
        Assert.Contains("===== 2026-11-30 09:05:00 =====", text);
        Assert.Contains("P+ Jukebox 1.2.3 on", text);
        Assert.Contains("While: saving a stage", text);
        Assert.Contains("the real cause", text);                    // inner exceptions too
        Assert.Contains(nameof(Thrown), text);                      // and where it happened
        Assert.True(text.IndexOf("outer") < text.IndexOf("second")); // newest at the bottom
    }

    [Fact]
    public void Write_KeepsTheFileSmall_DroppingTheOldestEntries()
    {
        using var t = new TempSetup();
        string big = new('x', 50_000);
        for (int i = 0; i < 30; i++) ErrorLog.Write(t.Root, new Exception($"entry {i} {big}"), "1.0.0");

        string path = Path.Combine(t.Root, ErrorLog.FileName);
        Assert.True(new FileInfo(path).Length <= ErrorLog.MaxBytes);
        string text = File.ReadAllText(path);
        Assert.StartsWith("===== ", text);                          // cut between whole entries
        Assert.Contains("entry 29 ", text);
        Assert.DoesNotContain("entry 0 ", text);
    }

    [Fact]
    public void Write_NeverThrows_WhenTheFileCantBeWritten()
    {
        using var t = new TempSetup();
        string notAFolder = Path.Combine(t.Root, "file.txt");
        File.WriteAllText(notAFolder, "");
        Assert.Null(ErrorLog.Write(notAFolder, Thrown(), "1.0.0"));
    }
}
