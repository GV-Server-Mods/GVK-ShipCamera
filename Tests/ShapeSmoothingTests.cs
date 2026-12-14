using System;
using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: a rover shook in and out under hard acceleration with Position lag 0, from its
// wheels moving the measured size. These pin the shape smoothing (CameraMath.SmoothShape).
public class ShapeSmoothingTests
{
    private const double Size = 4.8;
    private const double Zoom = 4.0;

    private static double Settled(double seconds) =>
        1.0 - (1.0 + 2.0 / CameraMath.ShapeSmoothSeconds * seconds) * Math.Exp(-2.0 / CameraMath.ShapeSmoothSeconds * seconds);

    // A 10 Hz, 0.3 m wobble of a 4.8 m size at zoom 4 (about 1.2 m of camera distance either way
    // unsmoothed) moves the camera distance less than 5 cm in all once it runs steadily, and less than
    // 6.5 cm counting the half second as it starts.
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void WheelChatterBarelyMovesTheCamera(int fps)
    {
        var dt = 1f / fps;
        var shape = new CameraMath.Smoothed();
        double low = double.MaxValue, high = double.MinValue, steadyLow = double.MaxValue, steadyHigh = double.MinValue;
        for (var k = 0; k < fps * 3; k++)
        {
            var distance = Zoom * CameraMath.SmoothShape(ref shape, Size + 0.3 * Math.Sin(2.0 * Math.PI * 10.0 * k * dt), dt, k == 0);
            low = Math.Min(low, distance);
            high = Math.Max(high, distance);
            if (k < fps)
                continue;
            steadyLow = Math.Min(steadyLow, distance);
            steadyHigh = Math.Max(steadyHigh, distance);
        }

        Assert.InRange(steadyHigh - steadyLow, 0.0, 0.05);
        Assert.InRange(high - low, 0.0, 0.065);
    }

    // A real change of shape, 1 m, eases in: past halfway in half a second, within 3 cm after one
    // second, never past the new size, and the same at 30, 60 and 144 frames a second.
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void AStepSettlesInAboutASecond(int fps)
    {
        var dt = 1f / fps;
        var shape = new CameraMath.Smoothed();
        CameraMath.SmoothShape(ref shape, Size, dt, true);
        for (var k = 1; k <= fps * 2; k++)
        {
            var size = CameraMath.SmoothShape(ref shape, Size + 1.0, dt, false);
            Assert.True(size <= Size + 1.0 + 1e-9, $"frame {k}: past the new size");
            var t = k * dt;
            Assert.InRange(size - Size, Settled(t) - 0.01, Settled(t) + 0.01);
            if (k == fps / 2)
                Assert.True(size - Size > 0.5);
            if (k == fps)
                Assert.InRange(Size + 1.0 - size, 0.0, 0.03);
        }
    }

    // Taking the seat (or a new grid) jumps to the new shape at once.
    [Fact]
    public void TakingTheSeatSnaps()
    {
        var shape = new CameraMath.Smoothed();
        CameraMath.SmoothShape(ref shape, Size, 1f / 60f, true);
        for (var k = 0; k < 10; k++)
            CameraMath.SmoothShape(ref shape, 20.0, 1f / 60f, false);
        Assert.Equal(9.0, CameraMath.SmoothShape(ref shape, 9.0, 1f / 60f, true));
        Assert.Equal(0.0, shape.Rate);
        Assert.Equal(9.0, CameraMath.SmoothShape(ref shape, 9.0, 1f / 60f, false));
    }

    // A rigid vehicle's shape comes back exactly as measured, every frame, so its camera is placed as
    // before.
    [Fact]
    public void ASteadyShapeIsUnchanged()
    {
        var shape = new CameraMath.Smoothed();
        CameraMath.SmoothShape(ref shape, Size, 1f / 60f, true);
        for (var k = 0; k < 600; k++)
            Assert.Equal(Size, CameraMath.SmoothShape(ref shape, Size, 1f / 60f, false));
    }
}
