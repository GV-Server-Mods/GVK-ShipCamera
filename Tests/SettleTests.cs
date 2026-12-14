using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the camera felt slow to settle into INVERTED VIEW. These fly a steady pull over
// the top and time, from the frame the loop view starts, how long the camera takes to settle where
// the ship camera sits in steady flight: a second rig flown the same way in space (the ship's up,
// no turn) gives that place. Settled is the look within LookDeg and the camera's place within
// PlaceShare of the arm's length (no floor, no walls, as in PlacementTests).
public class SettleTests
{
    private const float Dt = 1f / 60f;
    private const double Distance = 24.0;
    private const double Height = 2.0;
    private const float Blend = 30f;
    private const double LookDeg = 2.0;
    private const double PlaceShare = 0.05;

    // The simulation's slowest settle on 2026-12-13, at Look-up framing 0 and max and at the default
    // and a low look limit, is 1.07 seconds (the place, at full framing); it was 1.40 before the
    // place's ease went from two seconds to CameraRig.PlaceEaseSeconds.
    private const double SettleSeconds = 1.1;

    internal static IEnumerable<MatrixD> Flight(string name) => name switch
    {
        "slow pull 20" => Flights.Pull(20.0, 15.0),
        "medium pull 45" => Flights.Pull(45.0, 6.0),
        "fast pull 90" => Flights.Pull(90.0, 3.5),
        "banked 20, pull 45" => Flights.Pull(45.0, 6.0, 20.0),
        "rolling 10, pull 45" => Flights.Pull(45.0, 6.0, 0.0, 10.0),
        _ => throw new ArgumentException(name),
    };

    // Seconds from the loop view's start until the look and the place stay settled, while the loop
    // view lasts; and the loop view's entries.
    internal static (double Look, double Place, int Entries) Settle(IEnumerable<MatrixD> flight, float framing, float min, float max)
    {
        var rig = new CameraRig();
        var space = new CameraRig();
        var settings = new CameraRig.Settings
        {
            PitchMin = min, PitchMax = max, ChasePitch = -15f, ReturnToCenter = true, Framing = framing, FramingBlend = Blend,
        };
        int k = 0, entry = -1, lastLook = -1, lastPlace = -1, entries = 0;
        var was = false;
        foreach (var hull in flight)
        {
            var input = new CameraRig.Input
            {
                Hull = hull, OnPlanet = true, GravityUp = Vector3D.Up, Chasing = true, Settings = settings, Fresh = k == 0, Take = k == 0,
            };
            rig.Step(input, Dt);
            input.OnPlanet = false;
            input.GravityUp = hull.Up;
            space.Step(input, Dt);
            if (rig.Maneuver && !was)
            {
                entries++;
                if (entry < 0)
                    entry = k;
            }

            was = rig.Maneuver;
            if (entry >= 0 && rig.Maneuver)
            {
                var look = CameraMath.Direction(rig.Heading, rig.Up, rig.Pitch);
                var steady = CameraMath.Direction(space.Heading, space.Up, space.Pitch);
                if (MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(look, steady), -1.0, 1.0))) > LookDeg)
                    lastLook = k;
                if ((Camera(rig) - Camera(space)).Length() > PlaceShare * Distance)
                    lastPlace = k;
            }

            k++;
        }

        double Seconds(int frame) => frame < 0 ? 0.0 : (frame + 1 - entry) / 60.0;
        return (Seconds(lastLook), Seconds(lastPlace), entries);
    }

    private static Vector3D Camera(CameraRig rig) =>
        rig.PivotUp * Height - CameraMath.Direction(rig.Heading, rig.Up, CameraMath.OrbitPitch(rig.ArmPitch, 90f, Blend)) * Distance;

    [Theory]
    [InlineData("slow pull 20")]
    [InlineData("medium pull 45")]
    [InlineData("fast pull 90")]
    [InlineData("banked 20, pull 45")]
    [InlineData("rolling 10, pull 45")]
    public void SettlesIntoTheLoopViewQuickly(string name)
    {
        foreach (var framing in new[] { 0f, 35f })
        foreach (var (min, max) in new[] { (-60f, 85f), (-30f, 20f) })
        {
            var settle = Settle(Flight(name), framing, min, max);
            Assert.Equal(1, settle.Entries);
            Assert.True(settle.Look <= SettleSeconds, $"framing {framing}, limits {min}/{max}: look {settle.Look:F2} s");
            Assert.True(settle.Place <= SettleSeconds, $"framing {framing}, limits {min}/{max}: place {settle.Place:F2} s");
        }
    }

    // Owner, 2026-12-13: every motion of the turn starts and stops slowly, and a split-S turns the
    // picture upright in about two seconds. Its half roll is a big turn (CameraRig.BigRollDeg): it
    // takes CameraRig.BigTurnSeconds on the flat-topped S-curve, from rest to a steady roll and back
    // to rest. Over the turn's first and last twentieth the roll runs under a quarter of its peak; the
    // old flat cap reached its full 70 degrees a second within four frames.
    [Theory]
    [InlineData(120.0)]
    [InlineData(180.0)]
    public void SplitSRollStartsAndStopsSlowly(double pull)
    {
        var run = TransitionTests.Fly(Flights.SplitS(pull), -60f, 85f);
        var first = run.Shares.FindIndex(s => s > 0f);
        var full = run.Shares.FindIndex(s => s >= 1f);
        var rolls = new List<double>();
        for (var k = first; k <= full; k++)
            rolls.Add(Roll(run.Views[k - 1], run.Views[k]) / Dt);

        Assert.Equal(CameraRig.BigTurnSeconds / Dt, full - first + 1, 1.0);
        var steady = 180.0 / (1.0 - (CameraRig.BigEaseIn + CameraRig.BigEaseOut) / 2.0) / CameraRig.BigTurnSeconds;
        var peak = rolls.Max();
        Assert.InRange(peak, 0.9 * steady, 1.05 * steady);
        var ends = (int)(0.05 * rolls.Count);
        Assert.True(rolls.Take(ends).Max() <= 0.25 * peak, $"start {rolls.Take(ends).Max():F0} of {peak:F0}");
        Assert.True(rolls.Skip(rolls.Count - ends).Max() <= 0.25 * peak, $"end {rolls.Skip(rolls.Count - ends).Max():F0} of {peak:F0}");
    }

    // The picture's roll from one view to the next, about the line of sight.
    private static double Roll(MatrixD from, MatrixD to)
    {
        var up = from.Up - to.Forward * Vector3D.Dot(from.Up, to.Forward);
        return up.LengthSquared() < 1e-12 ? 0.0
            : MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(up), to.Up), -1.0, 1.0)));
    }
}
