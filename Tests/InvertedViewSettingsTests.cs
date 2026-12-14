using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the loop view can be turned off (Config.InvertedView), and its nose angles set
// per side (Config.InvertedNoseUp, InvertedNoseDown). These pin the toggle, the angles, their range
// and the barrel-roll floor under it.
public class InvertedViewSettingsTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3D Up = Vector3D.Up;
    private static readonly Vector3D Forward = Vector3D.Forward;

    private static TransitionTests.Run Fly(IEnumerable<MatrixD> flight, float noseUp = 0f, float noseDown = 0f, Func<int, bool> levelOnly = null) =>
        TransitionTests.Fly(flight, adjust: (frame, input) =>
        {
            input.Settings.NoseUpDeg = noseUp;
            input.Settings.NoseDownDeg = noseDown;
            input.Settings.LevelOnly = levelOnly != null && levelOnly(frame);
            return input;
        });

    // A hull with its nose at noseDeg (negative down), upright or upside down, held still for a second.
    private static IEnumerable<MatrixD> Hold(double noseDeg, bool upsideDown = false) =>
        Enumerable.Repeat(MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Forward, Up, (float)noseDeg),
            CameraMath.Direction(Forward, Up, (float)noseDeg + (upsideDown ? -90f : 90f))), 60);

    private static bool Enters(double noseDeg, float noseUp = 0f, float noseDown = 0f, bool upsideDown = false) =>
        Fly(Hold(noseDeg, upsideDown), noseUp, noseDown).Rig.Maneuver;

    // Off, a loop, a split-S and a dive keep the level camera the whole way, with no label (its
    // opacity is ShipShare).
    [Theory]
    [InlineData("loop", 120.0)]
    [InlineData("loop", 180.0)]
    [InlineData("split-S", 120.0)]
    [InlineData("dive", 180.0)]
    public void OffKeepsTheLevelCamera(string name, double pull)
    {
        var run = Fly(TransitionTests.Flight(name, pull), levelOnly: _ => true);
        Assert.Empty(run.Entries);
        Assert.All(run.Shares, share => Assert.Equal(0f, share));
    }

    // Turned off in a loop, the camera finishes the loop as if it were on and leaves by the usual exit:
    // leaving at once could turn it out while the nose points straight down, a one-frame change of 62.
    [Theory]
    [InlineData(120.0, 10)]
    [InlineData(120.0, 60)]
    [InlineData(180.0, 10)]
    [InlineData(180.0, 60)]
    public void TurningItOffInALoopFinishesTheLoop(double pull, int after)
    {
        var on = Fly(Flights.Loop(pull));
        var off = on.Entries[0] + after;
        var run = Fly(Flights.Loop(pull), levelOnly: frame => frame >= off);
        Assert.Equal(on.Entries, run.Entries);
        Assert.Equal(on.Exits, run.Exits);
        Assert.InRange(run.MostChange(), 0.0, 25.0);
    }

    // Each side switches at its own angle, nose up and nose down.
    [Theory]
    [InlineData(57f, 75f)]
    [InlineData(65f, 60f)]
    [InlineData(80f, 70f)]
    [InlineData(89f, 82f)]
    public void EachSideSwitchesAtItsAngle(float noseUp, float noseDown)
    {
        Assert.False(Enters(noseUp - 0.5, noseUp, noseDown));
        Assert.True(Enters(noseUp + 0.5, noseUp, noseDown));
        Assert.False(Enters(-(noseDown - 0.5), noseUp, noseDown));
        Assert.True(Enters(-(noseDown + 0.5), noseUp, noseDown));
    }

    // The way back is 10 degrees under the angle, on each side.
    [Theory]
    [InlineData(70.0, 60.0)]
    [InlineData(85.0, 80.0)]
    public void TheWayBackIsTenUnder(double upDeg, double downDeg)
    {
        foreach (var (angle, sign) in new[] { (upDeg, 1.0), (downDeg, -1.0) })
        {
            var hull = MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Forward, Up, (float)(sign * (angle - 9.5))), Up);
            var stays = MatrixD.CreateWorld(Vector3D.Zero, hull.Forward, CameraMath.Direction(Forward, Up, (float)(sign * (angle - 9.5)) + 90f));
            var leaves = MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Forward, Up, (float)(sign * (angle - 10.5))),
                CameraMath.Direction(Forward, Up, (float)(sign * (angle - 10.5)) + 90f));
            Assert.True(CameraMath.Maneuvering(stays.Up, stays.Forward, Up, true, upDeg, downDeg));
            Assert.False(CameraMath.Maneuvering(leaves.Up, leaves.Forward, Up, true, upDeg, downDeg));
        }
    }

    // Upside down the switch comes 15 degrees under the angle, but never under 57.
    [Theory]
    [InlineData(80f, 65.0)]
    [InlineData(75f, 60.0)]
    [InlineData(70f, 57.0)]
    [InlineData(57f, 57.0)]
    public void UpsideDownItSwitchesFifteenUnderButNotUnder57(float angle, double entry)
    {
        Assert.False(Enters(entry - 0.5, angle, angle, true));
        Assert.True(Enters(entry + 0.5, angle, angle, true));
        Assert.False(Enters(-(entry - 0.5), angle, angle, true));
        Assert.True(Enters(-(entry + 0.5), angle, angle, true));
    }

    // A hand-edited config file can't take the angles out of the sliders' range: 57 to 89 nose up,
    // 57 to 82 nose down, and 0 or NaN is the default.
    [Theory]
    [InlineData(30f, 75.0, 89.0, 57.0)]
    [InlineData(95f, 75.0, 89.0, 89.0)]
    [InlineData(30f, 60.0, 82.0, 57.0)]
    [InlineData(95f, 60.0, 82.0, 82.0)]
    [InlineData(70f, 60.0, 82.0, 70.0)]
    [InlineData(0f, 60.0, 82.0, 60.0)]
    [InlineData(float.NaN, 75.0, 89.0, 75.0)]
    public void TheAnglesStayInRange(float setting, double defaultDeg, double maxDeg, double expected) =>
        Assert.Equal(expected, CameraMath.NoseAngle(setting, defaultDeg, maxDeg), 6);

    [Fact]
    public void TheRigKeepsTheAnglesInRange()
    {
        Assert.False(Enters(-56.5, noseDown: 30f));
        Assert.True(Enters(-57.5, noseDown: 30f));
        Assert.True(Enters(-82.5, noseDown: 95f));
        Assert.True(Enters(89.5, noseUp: 95f));
        Assert.False(Enters(56.5, noseUp: 30f));
    }

    [Fact]
    public void TheDefaultsAre75UpAnd60Down()
    {
        Assert.False(Enters(74.5));
        Assert.True(Enters(75.5));
        Assert.False(Enters(-59.5));
        Assert.True(Enters(-60.5));
    }

    // At the lowest angles, 57 both ways, no barrel roll switches: the widest one's nose reaches 53.5
    // degrees while upside down.
    [Theory]
    [MemberData(nameof(RigTests.BarrelRolls), MemberType = typeof(RigTests))]
    public void BarrelRollsKeepTheLevelViewAtTheLowestAngles(double rollRate, double pitchRate)
    {
        Assert.Empty(Fly(Flights.BarrelRoll(rollRate, pitchRate), 57f, 57f).Entries);
        Assert.Empty(Fly(Flights.BarrelRoll(rollRate, pitchRate, 2.0), 57f, 57f).Entries);
    }
}
