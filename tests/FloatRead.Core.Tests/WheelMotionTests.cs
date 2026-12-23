namespace FloatRead.Core.Tests;

public class WheelMotionTests
{
    [Fact]
    public void NotchAcceleratesAndSlowsWithoutChangingDistance()
    {
        var wheel = new WheelMotion();
        wheel.Add(-120, 96, TimeSpan.Zero);
        Assert.Equal(0, wheel.Advance(TimeSpan.Zero, 1));
        var steps = Enumerable.Range(1, 4)
            .Select(i => wheel.Advance(TimeSpan.FromMilliseconds(i * 40), 1)).ToArray();
        Assert.Equal(new double[] { 15, 33, 33, 15 }, steps);
        Assert.False(wheel.IsMoving);
        Assert.Equal(0, wheel.Advance(TimeSpan.FromSeconds(1), 1));
    }

    [Theory]
    [InlineData(1, 16)]
    [InlineData(1.25, 7)]
    [InlineData(1.5, 33)]
    [InlineData(2, 250)]
    public void RepeatedNotchesPreserveDistanceAcrossFramesAndDpi(double dpi, int frameMs)
    {
        var wheel = new WheelMotion();
        double total = 0;
        wheel.Add(120, 93, TimeSpan.Zero);
        total += wheel.Advance(TimeSpan.FromMilliseconds(47), dpi);
        wheel.Add(240, 93, TimeSpan.FromMilliseconds(47));
        for (int ms = 47 + frameMs; ms < 500; ms += frameMs)
        {
            double step = wheel.Advance(TimeSpan.FromMilliseconds(ms), dpi);
            Assert.True(step <= 0);
            total += step;
        }
        Assert.Equal(-279, total, 8);
        Assert.False(wheel.IsMoving);
    }

    [Fact]
    public void ReversalAndCancellationDiscardPendingMovement()
    {
        var wheel = new WheelMotion();
        wheel.Add(-120, 96, TimeSpan.Zero);
        var mid = TimeSpan.FromMilliseconds(80);
        Assert.Equal(48, wheel.Advance(mid, 1));
        wheel.Add(120, 96, mid);
        Assert.True(wheel.Advance(TimeSpan.FromMilliseconds(96), 1) < 0);
        wheel.Clear();
        Assert.Equal(0, wheel.Advance(TimeSpan.FromSeconds(1), 1));
        Assert.False(wheel.IsMoving);
    }

    [Theory]
    [InlineData(1.25, 7)]
    [InlineData(1.5, 33)]
    [InlineData(1.75, 24)]
    public void FractionalDpiLandsOnTheCorrectRow(double dpi, int frameMs)
    {
        var wheel = new WheelMotion();
        var page = new PageLayout(new string('字', 1000));
        page.Arrange(160, 288, 32, _ => 16, default);
        foreach (int delta in new[] { -120, 120 })
        {
            wheel.Add(delta, 96, TimeSpan.Zero);
            for (int ms = frameMs; ms < 200; ms += frameMs)
                page.Scroll(wheel.Advance(TimeSpan.FromMilliseconds(ms), dpi));
            Assert.Equal(new Models.Position(delta < 0 ? 30 : 0, 0), page.Current);
        }
    }

    [Fact]
    public void SmallDeltasArePreservedAndZeroInputDoesNothing()
    {
        var wheel = new WheelMotion();
        wheel.Add(0, 90, TimeSpan.Zero);
        wheel.Add(120, 0, TimeSpan.Zero);
        Assert.False(wheel.IsMoving);
        wheel.Add(-1, 90, TimeSpan.Zero);
        Assert.Equal(0, wheel.Advance(TimeSpan.FromMilliseconds(40), 1));
        Assert.Equal(.75, wheel.Advance(TimeSpan.FromMilliseconds(80), 1));
        Assert.False(wheel.IsMoving);
    }
}
