using System;
using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the look limits stopped the view dead. They now ease the view in over the last
// CameraMath.LookLimitBand degrees and never let it pass.
public class LookLimitTests
{
    private const float Dt = 1f / 60f;
    private const float Min = -60f;
    private const float Max = 85f;

    [Theory]
    [InlineData(0f)]
    [InlineData(-47f)]
    [InlineData(72f)]
    public void TargetsWellInsideAreUntouched(float target) =>
        Assert.Equal(target, CameraMath.SoftLimit(target, Min, Max));

    [Fact]
    public void TargetsBendSmoothlyAndNeverReachTheLimit()
    {
        var last = CameraMath.SoftLimit(Min - 200f, Min, Max);
        var lastSlope = 0f;
        for (var target = Min - 200f + 0.1f; target <= Max + 200f; target += 0.1f)
        {
            var eased = CameraMath.SoftLimit(target, Min, Max);
            var slope = (eased - last) / 0.1f;
            Assert.True(eased >= Min && eased <= Max);
            Assert.True(slope >= 0f && slope <= 1.001f);
            Assert.True(Math.Abs(slope - lastSlope) < 0.02f || target < Min - 199f, $"kink at {target}");
            last = eased;
            lastSlope = slope;
        }

        Assert.True(CameraMath.SoftLimit(Max + 200f, Min, Max) > Max - 0.01f);
    }

    [Fact]
    public void LimitsCloserThanTwoBandsStillHold()
    {
        Assert.Equal(0f, CameraMath.SoftLimit(30f, 0f, 0f));
        Assert.Equal(0f, CameraMath.SoftLook(0f, 5f, 0f, 0f));
        Assert.InRange(CameraMath.SoftLimit(30f, -5f, 5f), 0f, 5f);
    }

    [Fact]
    public void FreeLookIsFullSpeedAwayFromTheLimits()
    {
        Assert.Equal(13f, CameraMath.SoftLook(10f, 3f, Min, Max));
        Assert.Equal(-33f, CameraMath.SoftLook(-30f, -3f, Min, Max));
        Assert.Equal(Max - 13f, CameraMath.SoftLook(Max - 10f, -3f, Min, Max), 4);  // away from a limit
    }

    // Holding the mouse up runs the view into the limit: it slows over the band and stops at the limit.
    [Fact]
    public void FreeLookSlowsIntoTheLimit()
    {
        var pitch = 40f;
        var lastStep = 3f;
        for (var frame = 0; frame < 600; frame++)
        {
            var next = CameraMath.SoftLook(pitch, 3f, Min, Max);
            Assert.True(next <= Max);
            Assert.True(next - pitch <= lastStep + 1e-4f);
            lastStep = next - pitch;
            pitch = next;
        }

        Assert.True(pitch > Max - 0.1f);
        Assert.Equal(Max, CameraMath.SoftLook(Max, 3f, Min, Max));
    }

    // The chase target sweeps down past the look down limit at a dive's 120 degrees a second. A hard
    // clamp would stop the view from 114 degrees a second to none in one frame (70 at the old pitch
    // chase rate of 6); the soft limit slows it over many frames (largest change 6.9 degrees a second
    // in a frame, 4.6 at the old rate). The sweep's own start isn't measured.
    [Fact]
    public void ChaseSlowsIntoTheLimitInsteadOfStopping()
    {
        Assert.True(Sweep(soft: false) > 100.0);
        Assert.True(Sweep(soft: true) < 7.5);
    }

    private static double Sweep(bool soft)
    {
        var pitch = -15f;
        var lastSpeed = 0.0;
        var most = 0.0;
        for (var frame = 1; frame < 120; frame++)
        {
            var raw = -15f - 120f * frame * Dt;
            var target = soft ? CameraMath.SoftLimit(raw, Min, Max) : raw;
            var next = CameraMath.ClampPitch(CameraMath.ChasePitch(pitch, target, Dt), Min, Max);
            Assert.True(next >= Min);
            var speed = (next - pitch) / Dt;
            if (frame > 20)
                most = Math.Max(most, Math.Abs(speed - lastSpeed));
            lastSpeed = speed;
            pitch = next;
        }

        return most;
    }
}
