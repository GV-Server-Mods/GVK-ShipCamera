using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: in a split-S the camera went into INVERTED VIEW too late, so the crosshair got
// lost. Upside down, not rolling and pulling, it now starts with the nose 15 degrees down, and a
// barrel roll still never switches.
public class SplitSTests
{
    private static readonly Vector3D Up = Vector3D.Up;

    // The crosshair is lost while the plane is upside down and its nose is more than half the game's
    // default 70 degree field of view from the middle of the screen.
    private const double HalfView = 35.0;

    private static double Tilt(MatrixD hull) =>
        MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(hull.Up, Up), -1.0, 1.0)));

    private static double LostSeconds(TransitionTests.Run run)
    {
        var lost = 0;
        for (var k = 0; k < run.Hulls.Count; k++)
        {
            var off = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(run.Hulls[k].Forward, run.Views[k].Forward), -1.0, 1.0)));
            if (Tilt(run.Hulls[k]) > 90.0 && off > HalfView)
                lost++;
        }

        return lost / 60.0;
    }

    // Before: the nose was 60 degrees down (1.35 s into a 45 degrees a second pull).
    [Theory]
    [InlineData(45.0)]
    [InlineData(60.0)]
    [InlineData(90.0)]
    [InlineData(120.0)]
    public void SplitSStartsWithTheNoseFifteenDown(double pull)
    {
        var run = TransitionTests.Fly(Flights.SplitSHeld(pull));
        Assert.Single(run.Entries);
        Assert.Single(run.Exits);
        var nose = CameraMath.PitchOf(run.Hulls[run.Entries[0]].Forward, Up);
        Assert.InRange(nose, -17.0, -14.0);
    }

    // At the default look limits the nose stays in the picture through the whole split-S. At a
    // look-down limit of -20 degrees the level view can't follow it, and the turn's roll runs no
    // faster than 70 degrees a second: before, 0.78, 0.58, 0.38 and 0.30 s were lost.
    [Theory]
    [InlineData(45.0, -60f, 0.0)]
    [InlineData(60.0, -60f, 0.0)]
    [InlineData(90.0, -60f, 0.0)]
    [InlineData(120.0, -60f, 0.0)]
    [InlineData(45.0, -20f, 0.10)]
    [InlineData(60.0, -20f, 0.43)]
    [InlineData(90.0, -20f, 0.33)]
    [InlineData(120.0, -20f, 0.27)]
    public void SplitSKeepsTheCrosshairInView(double pull, float min, double lostSeconds)
    {
        var run = TransitionTests.Fly(Flights.SplitSHeld(pull), min);
        Assert.True(LostSeconds(run) <= lostSeconds * 1.1 + 1.0 / 60.0, $"lost {LostSeconds(run):F2} s");
    }

    public static IEnumerable<object[]> BarrelRolls() =>
        from roll in new[] { 30.0, 45.0, 60.0, 90.0, 180.0, 360.0 }
        from pitch in new[] { -40.0, -30.0, -20.0, -10.0, 0.0, 10.0, 20.0, 30.0, 40.0 }
        select new object[] { roll, pitch };

    // A barrel roll from level, at 30 to 360 degrees a second of roll, with the nose drifting up to
    // 40 degrees a second either way, keeps the level view.
    [Theory]
    [MemberData(nameof(BarrelRolls))]
    public void BarrelRollKeepsTheLevelView(double rollRate, double pitchRate)
    {
        Assert.Empty(TransitionTests.Fly(Flights.BarrelRoll(rollRate, pitchRate)).Entries);
        Assert.Empty(TransitionTests.Fly(Flights.BarrelRoll(rollRate, pitchRate, 2.0)).Entries);
    }

    // Rolls into a split-S (a roll and a half, still rolling as the pull starts) and an Immelmann
    // (half a loop, then a half roll upright on top): one turn in, one out.
    [Fact]
    public void RollsIntoASplitSStartLaterWhileStillRolling()
    {
        var run = TransitionTests.Fly(Flights.SplitS(120.0, 540.0));
        Assert.Single(run.Entries);
        Assert.Single(run.Exits);
        Assert.InRange(CameraMath.PitchOf(run.Hulls[run.Entries[0]].Forward, Up), -25.0, -14.0);
    }

    [Theory]
    [InlineData(60.0)]
    [InlineData(120.0)]
    public void ImmelmannTurnsInAndOutOnce(double pull)
    {
        var run = TransitionTests.Fly(Flights.Immelmann(pull));
        Assert.Single(run.Entries);
        Assert.Single(run.Exits);
        Assert.True(run.MostChange() <= 25.0, $"change {run.MostChange():F1}");
    }

    private static MatrixD Attitude(double noseUpDeg, double bankDeg) =>
        MatrixD.CreateRotationZ(MathHelper.ToRadians(bankDeg)) * MatrixD.CreateRotationX(MathHelper.ToRadians(noseUpDeg));

    private static bool Entering(double noseUpDeg, double bankDeg, double away, double roll)
    {
        var hull = Attitude(noseUpDeg, bankDeg);
        return CameraMath.Maneuvering(hull.Up, hull.Forward, Up, false, away, roll);
    }

    [Theory]
    [InlineData(-20.0, 180.0, 30.0, 0.0, true)]     // split-S pull, roll finished
    [InlineData(-20.0, 180.0, 30.0, 60.0, false)]   // still rolling: a barrel roll
    [InlineData(-50.0, 180.0, 30.0, 30.0, false)]
    [InlineData(-20.0, 180.0, 5.0, 0.0, false)]     // drifting, not pulling
    [InlineData(-20.0, 180.0, -30.0, 0.0, false)]   // nose coming back up to the horizon
    [InlineData(-20.0, 130.0, 30.0, 0.0, false)]    // not far enough over
    [InlineData(20.0, 180.0, 30.0, 0.0, true)]      // inverted climb
    [InlineData(-10.0, 180.0, 30.0, 0.0, false)]
    [InlineData(-55.0, 170.0, 0.0, 0.0, false)]     // rover resting on its roof down a slope
    public void InvertedPullRule(double noseUpDeg, double bankDeg, double away, double roll, bool expected) =>
        Assert.Equal(expected, Entering(noseUpDeg, bankDeg, away, roll));

    [Fact]
    public void RollStepIsTheRollAboutTheNose()
    {
        var hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Up);
        var rolled = hull * MatrixD.CreateFromAxisAngle(hull.Forward, MathHelper.ToRadians(10.0));
        var pitched = MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Vector3D.Forward, Up, 10f), CameraMath.Direction(Vector3D.Forward, Up, 100f));
        Assert.Equal(10f, Math.Abs(CameraMath.RollStep(hull, rolled)), 3);
        Assert.Equal(0f, CameraMath.RollStep(hull, pitched), 3);
    }
}
