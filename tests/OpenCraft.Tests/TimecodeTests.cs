using OpenCraft.Core.Time;
using Xunit;

namespace OpenCraft.Tests;

public class TimecodeTests
{
    [Theory]
    [InlineData(0.0, 30, "00:00:00:00")]
    [InlineData(1.5, 30, "00:00:01:15")]
    [InlineData(61.0, 24, "00:01:01:00")]
    [InlineData(3661.5, 60, "01:01:01:30")]
    public void FormatsSecondsAsSmpteTimecode(double seconds, int fps, string expected)
    {
        string tc = RationalTime.FormatSecondsAsTimecode(seconds, fps);
        Assert.Equal(expected, tc);
    }

    [Fact]
    public void RationalArithmeticPreservesFrameAccuracy()
    {
        var a = RationalTime.FromFrameIndex(24, FrameRate.Fps24);
        var b = RationalTime.FromFrameIndex(12, FrameRate.Fps24);
        var sum = a + b;
        Assert.Equal(36, sum.ToFrameIndex(FrameRate.Fps24));
        Assert.Equal(1.5, sum.ToSeconds(), 4);
    }
}
