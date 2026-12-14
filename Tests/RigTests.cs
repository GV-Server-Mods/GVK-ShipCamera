using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: during the turn into and out of the loop view, CameraRig runs the level camera
// and the ship camera side by side and shows a blend of their views. These pin how the blend moves
// and what follows it: the INVERTED VIEW label, the bank hold, the mouse's steering axes and free look.
public class RigTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3D Up = Vector3D.Up;
    private static readonly Vector3D Forward = Vector3D.Forward;

    private static TransitionTests.Run Fly(IEnumerable<MatrixD> flight, Func<int, CameraRig.Input, CameraRig.Input> adjust = null) =>
        TransitionTests.Fly(flight, adjust: adjust);

    // Nose up by noseDeg, wings level, heading north (Forward).
    private static MatrixD Nose(double noseDeg) =>
        MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Forward, Up, (float)noseDeg), CameraMath.Direction(Forward, Up, (float)noseDeg + 90f));

    private static double Angle(Vector3D a, Vector3D b) =>
        MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1.0, 1.0)));

    // The turn into a straight loop takes the one second (CameraMath.ManeuverCutSeconds), starts and
    // stops slowly, and never steps by more than the smoothstep's steepest frame.
    [Theory]
    [InlineData(120.0)]
    [InlineData(180.0)]
    public void LoopTurnTakesOneSecondAndEasesInAndOut(double pull)
    {
        var run = Fly(Flights.Loop(pull));
        var first = run.Shares.FindIndex(s => s > 0f);
        var full = run.Shares.FindIndex(s => s >= 1f);
        Assert.Equal(run.Entries[0], first);
        Assert.Equal(CameraMath.ManeuverCutSeconds / Dt - 1f, full - first, 0);
        Assert.True(run.Shares[first] < 0.002f, $"first step {run.Shares[first]}");
        Assert.True(1f - run.Shares[full - 1] < 0.002f, $"last step {1f - run.Shares[full - 1]}");
        for (var k = first; k <= full; k++)
            Assert.InRange(run.Shares[k] - run.Shares[k - 1], 0f, 1.5f * Dt / CameraMath.ManeuverCutSeconds + 1e-4f);
    }

    // The INVERTED VIEW label's opacity is the ship camera's share: nothing before the loop, full
    // through it, nothing after, never jumping. Off a planet it never shows.
    [Fact]
    public void InvertedViewLabelFadesWithTheTurn()
    {
        var run = Fly(Flights.Loop(120.0));
        Assert.Equal(0f, run.Shares[run.Entries[0] - 1]);
        Assert.Equal(1f, run.Shares[run.Exits[0] - 1]);
        Assert.Equal(0f, run.Shares[run.Shares.Count - 1]);
        for (var k = 1; k < run.Shares.Count; k++)
            Assert.True(Math.Abs(run.Shares[k] - run.Shares[k - 1]) <= 1.5f * Dt + 1e-4f, $"jumped at frame {k}");

        var space = Fly(Flights.Loop(120.0), (frame, input) =>
        {
            input.OnPlanet = false;
            return input;
        });
        Assert.All(space.Shares, share => Assert.Equal(0f, share));
    }

    // The bank hold works only while the level camera alone is on screen.
    [Fact]
    public void BankHoldOnlyWhileLevel()
    {
        var run = Fly(Flights.Loop(120.0));
        for (var k = 0; k < run.Shares.Count; k++)
            Assert.Equal(run.Shares[k] == 0f, run.Levels[k]);
        Assert.Contains(false, run.Levels);
    }

    // Through a straight loop, over the top at 180 degrees a second, the mouse's pitch axis stays the
    // ship's right through the whole turn, so mouse up keeps pulling the nose up.
    [Theory]
    [InlineData(120.0)]
    [InlineData(180.0)]
    public void SteeringAxisStaysTheShipsRightThroughTheTurn(double pull)
    {
        var run = Fly(Flights.Loop(pull));
        for (var k = 1; k < run.Hulls.Count; k++)
            Assert.True(Vector3D.Distance(run.Hulls[k].Right, run.Steering[k]) < 1e-3, $"frame {k}, share {run.Shares[k]:F2}");
    }

    // In every flight the steering axis turns smoothly with the blend: no frame turns it more than
    // the plane itself turns plus SteeringStepDeg. The axes roll with the picture; with the split-S
    // roll on an S-curve peaking at CameraRig.TurnRollDegPerSec, the largest step is 3.4 degrees
    // (2.4 under the old flat cap).
    private const double SteeringStepDeg = 3.5;

    [Theory]
    [MemberData(nameof(TransitionTests.AllPeaks), MemberType = typeof(TransitionTests))]
    public void SteeringAxisNeverJumps(TransitionTests.Peak peak)
    {
        var run = TransitionTests.Fly(TransitionTests.Flight(peak.Name, peak.Pull), peak.Min, peak.Max);
        for (var k = 2; k < run.Hulls.Count; k++)
        {
            var plane = run.HullSpin(k).Length() * Dt;
            Assert.True(Angle(run.Steering[k - 1], run.Steering[k]) <= plane + SteeringStepDeg,
                $"frame {k}: {Angle(run.Steering[k - 1], run.Steering[k]):F1} against the plane's {plane:F1}");
        }
    }

    // A split-S ends the loop before the turn into it has finished: the turn in carries on to the
    // ship camera, then turns out, with no reversal.
    [Theory]
    [InlineData(180.0)]
    [InlineData(165.0)]
    public void SplitSFinishesItsTurnInBeforeTurningOut(double roll)
    {
        var run = Fly(Flights.SplitS(120.0, roll));
        var full = run.Shares.IndexOf(1f);
        Assert.True(run.Exits[0] < full, $"exit {run.Exits[0]}, full {full}");
        for (var k = 1; k < run.Shares.Count; k++)
            Assert.True(k <= full ? run.Shares[k] >= run.Shares[k - 1] : run.Shares[k] <= run.Shares[k - 1], $"turned back at frame {k}");
    }

    // A new loop during the turn out reverses it: the share's speed turns round over
    // CameraRig.TurnReverseSeconds. The share's step changes by no more than the slew allows; an
    // instant reversal would change it by up to 0.05 in a frame.
    [Fact]
    public void TurnOutReversesSmoothlyForANewLoop()
    {
        var flight = Enumerable.Repeat(Nose(0.0), 60)
            .Concat(Enumerable.Repeat(Nose(80.0), 120))
            .Concat(Enumerable.Repeat(Nose(0.0), 24))
            .Concat(Enumerable.Repeat(Nose(80.0), 120));
        var run = Fly(flight);
        Assert.Equal(2, run.Entries.Count);
        var turnBack = run.Entries[1];
        var lowest = run.Shares.Skip(turnBack).Take(60).Min();
        Assert.True(lowest > 0.3f && lowest < 0.9f, $"lowest {lowest}");
        for (var k = turnBack - 5; k < turnBack + 30; k++)
        {
            var change = (run.Shares[k + 1] - run.Shares[k]) - (run.Shares[k] - run.Shares[k - 1]);
            Assert.True(Math.Abs(change) < 0.005f, $"frame {k}: {change:F4}");
        }
    }

    // Owner, 2026-12-13 (defined here): Alt held during a turn aims both cameras with the mouse, each
    // about its own up; neither chases and the blend carries on. Nothing jumps beyond the mouse's own
    // turn, the view ends turned by the summed input, and the angle kept when Alt is released (return
    // to center off) is the one of the camera on screen more.
    [Fact]
    public void FreeLookDuringATurnMovesBothCameras()
    {
        const float left = 0.5f;
        var entry = Fly(Flights.Loop(120.0)).Entries[0];
        TransitionTests.Run Hold(float look) => Fly(Flights.Loop(120.0), (frame, input) =>
        {
            input.Settings.ReturnToCenter = false;
            if (frame >= entry && frame < entry + 60)
            {
                input.FreeLook = true;
                input.Look = new Vector2(0f, look);
            }

            return input;
        });

        var still = Hold(0f);
        var looked = Hold(left);
        Assert.True(looked.MostChange() <= still.MostChange() + left / Dt + 1.0, $"{looked.MostChange():F1} against {still.MostChange():F1}");

        // The yaw, about two different ups, adds a roll between the cameras, which stretches the turn
        // by five frames (CameraRig.TurnRollDegPerSec).
        var end = entry + 59;
        Assert.InRange(looked.Shares[end], 0.99f, 1f);
        Assert.InRange(looked.Shares.FindIndex(entry, s => s >= 1f) - end, 0, 6);
        var hull = looked.Hulls[end];
        var turned = CameraMath.YawBetween(CameraMath.Flatten(still.Views[end].Forward, hull.Up, hull.Forward),
            CameraMath.Flatten(looked.Views[end].Forward, hull.Up, hull.Forward), hull.Up);
        Assert.InRange(Math.Abs(turned), 60 * left - 1f, 60 * left + 1f);
        Assert.InRange(Math.Abs(looked.Rig.YawOffset - still.Rig.YawOffset), 60 * left - 1f, 60 * left + 1f);
    }

    // Climbing a loop banked 15 degrees, the nose's direction across the ground swings round as the
    // nose nears straight up; the level camera's target (CameraRig.LevelHeading) holds.
    [Fact]
    public void LevelHeadingHoldsInABankedPull()
    {
        var run = Fly(Flights.Loop(120.0, 15.0));
        var start = run.Hulls[0];
        var startHeading = CameraMath.Flatten(start.Forward, Up, Forward);
        double flat = 0.0, level = 0.0;
        for (var k = 0; k < run.Entries[0]; k++)
        {
            var hull = run.Hulls[k];
            flat = Math.Max(flat, Angle(startHeading, CameraMath.Flatten(hull.Forward, Up, Forward)));
            level = Math.Max(level, Angle(startHeading, CameraRig.LevelHeading(hull, Up, Forward)));
        }

        Assert.True(flat > 60.0, $"nose's direction {flat:F0}");
        Assert.True(level < 15.0, $"level camera's target {level:F0}");
    }

    // Upside down the level line points back the way the plane came, so the target stays the nose's
    // direction across the ground.
    [Fact]
    public void LevelHeadingIsTheNosesDirectionUpsideDown()
    {
        var hull = MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Forward, Up, 45f), CameraMath.Direction(Forward, Up, -45f));
        Assert.True(Vector3D.Distance(CameraMath.Flatten(hull.Forward, Up, Forward), CameraRig.LevelHeading(hull, Up, Forward)) < 1e-9);
    }

    // A barrel roll from level never switches to the ship's up, rolling at 30 to 360 degrees a second,
    // once or twice round, with the nose drifting up to 40 degrees a second either way (owner,
    // 2026-12-13: the switch yanked the camera in a barrel roll).
    public static IEnumerable<object[]> BarrelRolls() =>
        from roll in new[] { 30.0, 60.0, 90.0, 180.0, 360.0 }
        from pitch in new[] { -40.0, -20.0, 0.0, 20.0, 40.0 }
        select new object[] { roll, pitch };

    [Theory]
    [MemberData(nameof(BarrelRolls))]
    public void BarrelRollKeepsTheLevelView(double rollRate, double pitchRate)
    {
        Assert.Empty(Fly(Flights.BarrelRoll(rollRate, pitchRate)).Entries);
        Assert.Empty(Fly(Flights.BarrelRoll(rollRate, pitchRate, 2.0)).Entries);
    }
}
