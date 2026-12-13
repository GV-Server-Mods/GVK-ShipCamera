using System;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

public class CameraMathTests
{
    private const double Eps = 1e-6;
    private static readonly Vector3D Up = Vector3D.Up;
    private static readonly Vector3D Forward = Vector3D.Forward;

    [Theory]
    [InlineData(-70f, -60f)]
    [InlineData(-60f, -60f)]
    [InlineData(10f, 10f)]
    [InlineData(85f, 85f)]
    [InlineData(90f, 85f)]
    public void PitchClampsToLimits(float pitch, float expected) =>
        Assert.Equal(expected, CameraMath.ClampPitch(pitch, -60f, 85f));

    private const float Air = 90f;

    [Theory]
    [InlineData(-45f)]
    [InlineData(0f)]
    [InlineData(40f)]
    [InlineData(70f)]
    public void InOpenAirTheArmFollowsTheView(float pitch) =>
        Assert.Equal(pitch, CameraMath.OrbitPitch(pitch, Air, 12f));

    [Theory]
    [InlineData(20f)]
    [InlineData(30f)]
    [InlineData(85f)]
    public void ArmHoldsAtTheFloorPastTheBlend(float pitch) =>
        Assert.Equal(8f, CameraMath.OrbitPitch(pitch, 8f, 12f), 5);

    [Fact]
    public void NoBlendStopsHardAtTheFloor()
    {
        Assert.Equal(5f, CameraMath.OrbitPitch(5f, 8f, 0f));
        Assert.Equal(8f, CameraMath.OrbitPitch(8.1f, 8f, 0f));
        Assert.Equal(8f, CameraMath.OrbitPitch(85f, 8f, 0f));
    }

    [Fact]
    public void FloorPitchMeetsTheFloor()
    {
        Assert.Equal(30f, CameraMath.FloorPitch(15.0, 30.0), 4);
        Assert.Equal(-30f, CameraMath.FloorPitch(-15.0, 30.0), 4);
        Assert.Equal(90f, CameraMath.FloorPitch(500.0, 30.0), 4);
    }

    // Pivot heightAboveFloor metres above the ground floor, camera 30 m out.
    private static double CameraHeight(float pitch, double heightAboveFloor, float blend, float framing = 0f)
    {
        var floorPitch = CameraMath.FloorPitch(heightAboveFloor, 30.0);
        var arm = CameraMath.OrbitPitch(CameraMath.FramedPitch(pitch, framing, blend), floorPitch, blend);
        var orbit = CameraMath.Direction(Forward, Up, arm);
        return heightAboveFloor - orbit.Y * 30.0;
    }

    [Theory]
    [InlineData(-30f, -30f)]
    [InlineData(0f, 0f)]
    [InlineData(20f, 10f)]
    [InlineData(40f, 20f)]
    [InlineData(85f, 65f)]
    public void FramingTrailsTheViewWhenLookingUp(float pitch, float expected) =>
        Assert.Equal(expected, CameraMath.FramedPitch(pitch, 20f, 0f), 4);

    [Fact]
    public void NoFramingFollowsTheView() => Assert.Equal(60f, CameraMath.FramedPitch(60f, 0f, 12f));

    // Owner, 2026-12-06: framing was harsh even at the largest blend. The camera's swing now keeps
    // the looking-down rate through level view and, with a blend, never stops while looking up.
    [Theory]
    [InlineData(0f, 0.24f)]
    [InlineData(12f, 0.5f)]
    [InlineData(30f, 0.69f)]
    public void FramingEasesInWithTheBlend(float blend, float minRate)
    {
        const float step = 0.01f;
        var rateAtLevel = (CameraMath.FramedPitch(step, 20f, blend) - CameraMath.FramedPitch(0f, 20f, blend)) / step;
        Assert.True(rateAtLevel > 0.99f, $"kink at level view: rate {rateAtLevel}");

        for (var p = 0f; p <= 85f; p += step)
        {
            var rate = (CameraMath.FramedPitch(p + step, 20f, blend) - CameraMath.FramedPitch(p, 20f, blend)) / step;
            Assert.True(rate >= minRate, $"swing slowed to {rate} at pitch {p}");
        }
    }

    // Owner, 2026-12-06: high in the air, looking up showed the grid's belly in mid-screen.
    [Theory]
    [InlineData(12f, 500.0, 20f)]
    [InlineData(12f, 4.0, 20f)]
    [InlineData(0f, 500.0, 35f)]
    [InlineData(30f, 0.0, 10f)]
    public void FramingKeepsTheCameraDroppingSmoothly(float blend, double heightAboveFloor, float framing)
    {
        var previous = CameraHeight(-60f, heightAboveFloor, blend, framing);
        for (var p = -59.9f; p <= 85f; p += 0.1f)
        {
            var height = CameraHeight(p, heightAboveFloor, blend, framing);
            Assert.True(height <= previous + 1e-9, $"camera rose at pitch {p}");
            Assert.True(previous - height < 0.1, $"camera jumped at pitch {p}");
            Assert.True(height >= -1e-4, $"camera below the floor at pitch {p}");
            previous = height;
        }
    }

    // Owner, 2026-12-06: at the ground floor the camera climbed back up while looking up further.
    [Theory]
    [InlineData(0f, 0.0)]
    [InlineData(12f, 0.0)]
    [InlineData(12f, 4.0)]
    [InlineData(12f, 100.0)]
    [InlineData(30f, 4.0)]
    [InlineData(45f, -3.0)]
    public void LookingUpNeverRaisesTheCameraOrSinksItBelowTheFloor(float blend, double heightAboveFloor)
    {
        var previous = CameraHeight(-60f, heightAboveFloor, blend);
        for (var p = -59.9f; p <= 85f; p += 0.1f)
        {
            var height = CameraHeight(p, heightAboveFloor, blend);
            Assert.True(height <= previous + 1e-9, $"camera rose at pitch {p}");
            Assert.True(previous - height < 0.1, $"camera jumped at pitch {p}");
            Assert.True(height >= -1e-4, $"camera below the floor at pitch {p}");
            previous = height;
        }
    }

    // Owner, 2026-12-06: high in the air the camera keeps dropping as the view tilts up.
    [Fact]
    public void InOpenAirTheCameraKeepsDropping() =>
        Assert.True(CameraHeight(60f, 500.0, 12f) < CameraHeight(30f, 500.0, 12f) - 10.0);

    [Theory]
    [InlineData(12f)]
    [InlineData(30f)]
    public void ArmIsContinuousWhereTheBlendStarts(float blend) =>
        Assert.Equal(CameraMath.OrbitPitch(20f - blend - 0.01f, 20f, blend), CameraMath.OrbitPitch(20f - blend + 0.01f, 20f, blend), 1);

    private static readonly Vector2 Mouse = new Vector2(2f, 3f);

    private static void Steer(Vector3D right, Vector3D up, Vector3D backward, out Vector2 rotation, out float roll) =>
        CameraMath.CameraRelativeSteer(Mouse, Vector3D.Right, Up, right, up, backward, out rotation, out roll);

    [Fact]
    public void LevelHullSteersAsVanilla()
    {
        Steer(Vector3D.Right, Vector3D.Up, Vector3D.Backward, out var rotation, out var roll);
        Assert.Equal(Mouse, rotation);
        Assert.Equal(0f, roll);
    }

    // Owner, 2026-12-06: upside down the mouse steered inverted.
    [Fact]
    public void UpsideDownHullInvertsBothAxes()
    {
        Steer(Vector3D.Left, Vector3D.Down, Vector3D.Backward, out var rotation, out var roll);
        Assert.Equal(-Mouse, rotation);
        Assert.Equal(0f, roll);
    }

    [Fact]
    public void HullOnItsSideSwapsYawAndPitch()
    {
        Steer(Vector3D.Down, Vector3D.Right, Vector3D.Backward, out var rotation, out _);
        Assert.Equal(new Vector2(-3f, 2f), rotation);
    }

    // The gyro torque the game makes from the input, in the hull's axes: MyShipController.MoveAndRotate
    // keeps -rotation / 20 inside a circle of 1 and takes -roll * 0.2; MyGridGyroSystem clamps each axis to 1.
    private static Vector3D GameTorque(Vector2 rotation, float roll, Vector3D right, Vector3D up, Vector3D backward)
    {
        var pitchYaw = Vector2.ClampToSphere(rotation / CameraMath.FullTorqueInput, 1f);
        var local = Vector3.Clamp(new Vector3(-pitchYaw.X, -pitchYaw.Y, -roll * 0.2f), -Vector3.One, Vector3.One);
        return right * local.X + up * local.Y + backward * local.Z;
    }

    // Owner, 2026-12-13: yawing hard with the nose up or down, the roll fell behind and the bank drifted.
    // A hard flick still turns about gravity's up, at full torque on its strongest axis.
    [Theory]
    [InlineData(20.0, 60f)]
    [InlineData(45.0, 60f)]
    [InlineData(70.0, 60f)]
    [InlineData(-20.0, 60f)]
    [InlineData(-45.0, -60f)]
    [InlineData(-70.0, 60f)]
    [InlineData(70.0, 25f)]
    public void HardYawWithPitchTurnsAboutGravityUp(double noseUpDeg, float yaw)
    {
        var hull = MatrixD.CreateRotationX(MathHelper.ToRadians(noseUpDeg));
        CameraMath.CameraRelativeSteer(new Vector2(0f, yaw), Vector3D.Right, Up, hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
        var torque = GameTorque(rotation, roll, hull.Right, hull.Up, hull.Backward);

        var axis = Vector3D.Normalize(torque);
        Assert.True(Vector3D.Cross(axis, Up).Length() < 1e-5, $"turn axis {axis} is off gravity's up");
        var local = new Vector3D(Vector3D.Dot(torque, hull.Right), Vector3D.Dot(torque, hull.Up), Vector3D.Dot(torque, hull.Backward));
        Assert.Equal(1.0, Math.Max(Math.Abs(local.Y), Math.Abs(local.Z)), 5);
        Assert.InRange(roll, -5f, 5f);
    }

    // Below full torque nothing is scaled: a gentle turn steers exactly as before.
    [Fact]
    public void GentleYawWithPitchIsNotScaled()
    {
        var hull = MatrixD.CreateRotationX(MathHelper.ToRadians(45.0));
        CameraMath.CameraRelativeSteer(new Vector2(0f, 10f), Vector3D.Right, Up, hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
        Assert.Equal(10.0 * Math.Cos(Math.PI / 4), rotation.Y, 4);
        Assert.Equal(-10.0 * Math.Sin(Math.PI / 4) / 4.0, roll, 4);
    }

    // Nose straight up: turning about gravity's up is a roll for the hull, at the gyro scale.
    [Fact]
    public void NoseUpHullYawsWithRoll()
    {
        Steer(Vector3D.Right, Vector3D.Backward, Vector3D.Down, out var rotation, out var roll);
        Assert.Equal(new Vector2(2f, 0f), rotation);
        Assert.Equal(-0.75f, roll, 5);
    }

    // Owner, 2026-12-13: the camera spun round the plane in a loop. The loop rule switches to the
    // ship's up once the nose passes 75 degrees above or below the horizon, and back once the plane
    // is upright again. A roll alone never switches (owner: a barrel roll yanked the camera).
    private static MatrixD Attitude(double noseUpDeg, double bankDeg) =>
        MatrixD.CreateRotationZ(MathHelper.ToRadians(bankDeg)) * MatrixD.CreateRotationX(MathHelper.ToRadians(noseUpDeg));

    private static bool Maneuvering(double noseUpDeg, double bankDeg, bool was = false)
    {
        var hull = Attitude(noseUpDeg, bankDeg);
        return CameraMath.Maneuvering(hull.Up, hull.Forward, Up, was);
    }

    [Theory]
    [InlineData(0.0, 0.0)]      // level flight
    [InlineData(0.0, 60.0)]     // normal banked turn
    [InlineData(0.0, -60.0)]
    [InlineData(0.0, 90.0)]     // knife-edge
    [InlineData(20.0, 70.0)]    // climbing banked turn
    [InlineData(0.0, 120.0)]    // rolled past knife-edge
    [InlineData(0.0, 180.0)]    // inverted by a roll
    [InlineData(-20.0, 180.0)]
    [InlineData(40.0, 0.0)]     // rover climbing a 40 degree slope
    [InlineData(60.0, 0.0)]     // rover on a 60 degree slope
    [InlineData(70.0, 0.0)]
    [InlineData(-60.0, 0.0)]    // rover down a 60 degree slope
    [InlineData(0.0, 30.0)]     // rover across a 30 degree side slope
    [InlineData(30.0, 30.0)]    // rover climbing across a slope
    [InlineData(10.0, 180.0)]   // rover on its roof
    [InlineData(60.0, 90.0)]    // rover on its side on a 60 degree slope
    [InlineData(55.0, 150.0)]   // rover tumbling down a steep slope
    [InlineData(-55.0, 170.0)]
    public void LevelBankedRolledAndRoverAttitudesKeepGravityUp(double noseUpDeg, double bankDeg) =>
        Assert.False(Maneuvering(noseUpDeg, bankDeg));

    [Theory]
    [InlineData(80.0, 0.0)]     // climbing into a loop
    [InlineData(-80.0, 0.0)]    // diving into a split-S
    [InlineData(-80.0, 180.0)]  // pulling down from inverted (split-S)
    [InlineData(80.0, 40.0)]
    public void NosePastTheLevelSwitchesAtOnce(double noseUpDeg, double bankDeg) =>
        Assert.True(Maneuvering(noseUpDeg, bankDeg));

    // A full barrel roll with the nose wobbling 10 degrees never switches, in either direction.
    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public void BarrelRollKeepsGravityUp(double direction)
    {
        var on = false;
        for (var step = 0; step <= 360; step++)
        {
            on = Maneuvering(10.0 * Math.Sin(MathHelper.ToRadians(step * 2.0)), direction * step, on);
            Assert.False(on, $"switched at roll {step}");
        }
    }

    // Owner, 2026-12-13: a loop flown with a 15 degree bank tops out at a nose of 75 degrees, and a
    // split-S from 165 degrees of roll bottoms out at -75, so the 75 degree rule never switched them.
    // The plane pitches about its own wing line, tilted by the bank.
    private static MatrixD BankedPull(double pitchedDeg, double bankDeg) =>
        MatrixD.CreateRotationX(MathHelper.ToRadians(pitchedDeg)) * MatrixD.CreateRotationZ(MathHelper.ToRadians(bankDeg));

    [Theory]
    [InlineData(15.0, 85.0, 100.0)]    // banked loop: switches just past the top
    [InlineData(-15.0, 85.0, 100.0)]
    [InlineData(25.0, 85.0, 100.0)]
    [InlineData(165.0, 30.0, 85.0)]    // split-S from 165 degrees of roll: switches pulling down
    [InlineData(-165.0, 30.0, 85.0)]
    public void PullingOverTheTopSwitchesEvenWithBank(double bankDeg, double earliest, double latest)
    {
        var on = false;
        var oldRule = false;
        var switchedAt = -1.0;
        for (var pitched = 0.0; pitched <= 360.0; pitched += 1.0)
        {
            var hull = BankedPull(pitched, bankDeg);
            on = CameraMath.Maneuvering(hull.Up, hull.Forward, Up, on);
            oldRule |= Math.Abs(CameraMath.PitchOf(hull.Forward, Up)) > CameraMath.ManeuverNoseDeg + 0.5;
            if (on && switchedAt < 0.0)
                switchedAt = pitched;
        }

        Assert.False(oldRule);
        Assert.InRange(switchedAt, earliest, latest);
    }

    // A loop pitches the nose through 360 degrees: the ship's up from 75 degrees until the plane is
    // upright again near the bottom.
    [Fact]
    public void LoopKeepsTheShipsUpUntilUpright()
    {
        var on = false;
        for (var nose = 0; nose <= 360; nose++)
        {
            on = Maneuvering(nose, 0.0, on);
            if (nose <= 75 || nose >= 300)
                Assert.False(on, $"ship's up at nose {nose}");
            else if (nose >= 76 && nose <= 290)
                Assert.True(on, $"gravity's up at nose {nose}");
        }
    }

    // Immelmann: half a loop, then a roll upright at the top. The ship's up holds while the plane is
    // inverted and ends once it has rolled under 80 degrees from upright.
    [Fact]
    public void ImmelmannLeavesTheShipsUpWhenRolledUpright()
    {
        var on = false;
        for (var nose = 0; nose <= 180; nose++)
            on = Maneuvering(nose, 0.0, on);
        Assert.True(on);

        for (var roll = 0; roll <= 180; roll++)
        {
            on = Maneuvering(180.0, roll, on);
            if (roll <= 95 || roll >= 105)
                Assert.Equal(roll <= 95, on);
        }
    }

    // The gap between entry and exit levels is the only guard against flicker: a nose wobbling round
    // 75 degrees switches once, and one wobbling round 65 degrees after the loop switches back once.
    [Fact]
    public void WobbleNearALevelSwitchesOnce()
    {
        var on = false;
        var switches = 0;
        for (var i = 0; i < 40; i++)
        {
            var was = on;
            on = Maneuvering(i % 2 == 0 ? 74.0 : 76.0, 0.0, on);
            switches += on != was ? 1 : 0;
        }
        Assert.True(on);

        for (var i = 0; i < 40; i++)
        {
            var was = on;
            on = Maneuvering(i % 2 == 0 ? 64.0 : 66.0, 0.0, on);
            switches += on != was ? 1 : 0;
        }
        Assert.False(on);
        Assert.Equal(2, switches);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(60.0, 0.0)]
    [InlineData(0.0, 70.0)]
    public void UprightPlaneLeavesTheShipsUpAtOnce(double noseUpDeg, double bankDeg) =>
        Assert.False(Maneuvering(noseUpDeg, bankDeg, was: true));

    [Theory]
    [InlineData(70.0, 0.0)]
    [InlineData(0.0, 90.0)]
    [InlineData(0.0, 180.0)]
    public void InvertedOrSteepAfterALoopKeepsTheShipsUp(double noseUpDeg, double bankDeg) =>
        Assert.True(Maneuvering(noseUpDeg, bankDeg, was: true));

    // Owner, 2026-12-13: smooth transitions, a quarter second was far too fast. The loop cut eases over
    // one second: the up turns toward the ship's up a little more every step, never jumping.
    [Fact]
    public void LoopCutIsSmooth()
    {
        Assert.Equal(1f, CameraMath.ManeuverCutSeconds);
        var hull = Attitude(80.0, 0.0);
        CameraMath.CutArc(Up, hull.Up, Forward, out var axis, out var angle);
        var lastLeft = angle;
        for (var step = 1; step <= 100; step++)
        {
            var easedUp = CameraMath.EaseUp(hull.Up, axis, angle, step / 100f);
            var left = Math.Acos(MathHelper.Clamp(Vector3D.Dot(easedUp, hull.Up), -1.0, 1.0));
            Assert.True(left <= lastLeft + 1e-9, $"turned back at step {step}");
            Assert.True(lastLeft - left < angle * 0.02, $"jumped at step {step}");
            lastLeft = left;
        }
        Assert.Equal(0.0, lastLeft, 4);
    }

    // A fast pull: the nose is past vertical when the cut starts. Flattened onto gravity's up it points
    // back the way the plane came; the cut heading starts level on the plane's side, turns smoothly
    // through the whole ease and ends on the ship's forward. The mouse's pitch axis, laid on the same
    // eased up, stays the ship's right, so pulling back keeps pulling the nose up through the ease.
    [Theory]
    [InlineData(100.0)]
    [InlineData(-100.0)]
    [InlineData(80.0)]
    public void CutHeadingDoesNotFlipPastVertical(double noseUpDeg)
    {
        var hull = Attitude(noseUpDeg, 0.0);
        CameraMath.CutArc(Up, hull.Up, Forward, out var axis, out var angle);
        if (Math.Abs(noseUpDeg) > 90.0)
            Assert.True(Vector3D.Dot(CameraMath.Flatten(hull.Forward, Up, Forward), Forward) < -0.99);

        var last = Forward;
        for (var step = 0; step <= 100; step++)
        {
            var progress = step / 100f;
            var easedUp = CameraMath.EaseUp(hull.Up, axis, angle, progress);
            var cutHeading = CameraMath.CutHeading(hull.Forward, easedUp, axis, angle, progress, Forward);
            Assert.Equal(0.0, Vector3D.Dot(cutHeading, easedUp), 5);
            Assert.True(Vector3D.Dot(cutHeading, last) > 0.99, $"heading jumped at progress {progress}");
            Assert.True(Vector3D.Distance(hull.Right, CameraMath.SteeringRight(cutHeading, easedUp, Forward)) < Eps,
                $"pitch axis left the ship's right at progress {progress}");
            last = cutHeading;
        }

        Assert.True(Vector3D.Distance(Forward, CameraMath.CutHeading(hull.Forward, Up, axis, angle, 0f, Forward)) < Eps);
        Assert.True(Vector3D.Distance(hull.Forward, CameraMath.CutHeading(hull.Forward, hull.Up, axis, angle, 1f, Forward)) < Eps);
    }

    // The plane keeps pulling at 180 degrees a second through the whole one-second ease, past vertical
    // and over the top: the chase heading never flips or jumps, stays square to the eased up, and the
    // mouse's pitch axis stays the ship's right, so the mouse and the view stay in step.
    [Fact]
    public void LongEaseFollowsAFastPullOverTheTop()
    {
        const float dt = 1f / 60f;
        var cutHull = Attitude(76.0, 0.0);
        CameraMath.CutArc(Up, cutHull.Up, Forward, out var axis, out var angle);
        var last = Forward;
        for (var frame = 0; frame <= 60; frame++)
        {
            var t = frame * dt;
            var hull = Attitude(76.0 + 180.0 * t, 0.0);
            var progress = t / CameraMath.ManeuverCutSeconds;
            var easedUp = CameraMath.EaseUp(hull.Up, axis, angle, progress);
            var cutHeading = CameraMath.CutHeading(hull.Forward, easedUp, axis, angle, progress, last);
            Assert.Equal(0.0, Vector3D.Dot(cutHeading, easedUp), 5);
            Assert.True(Vector3D.Dot(cutHeading, last) > 0.99, $"heading jumped at {t:0.00} s");
            Assert.True(Vector3D.Distance(hull.Right, CameraMath.SteeringRight(cutHeading, easedUp, last)) < Eps,
                $"pitch axis left the ship's right at {t:0.00} s");
            last = cutHeading;
        }
    }

    // Owner, 2026-12-13: a marker while the camera rides the ship's up for a loop.
    [Theory]
    [InlineData(false, 0f)]     // gravity's up: hidden (also space, vanilla, mouse on camera, passengers)
    [InlineData(true, 1f)]      // ship's up for a loop: shown
    public void ShipUpMarkerShowsOnlyInTheLoopUp(bool shipUp, float alpha) =>
        Assert.Equal(alpha, CameraMath.ShipUpIndicatorAlpha(shipUp, null));

    [Fact]
    public void ShipUpMarkerReadsInvertedView() =>
        Assert.Equal("INVERTED VIEW", CameraMath.ShipUpLabel);

    // It fades with the camera's turn: from nothing to full going in, from full to nothing coming out,
    // a little more every step and never jumping.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShipUpMarkerFadesWithTheEase(bool shipUp)
    {
        var last = CameraMath.ShipUpIndicatorAlpha(shipUp, 0f);
        Assert.Equal(shipUp ? 0f : 1f, last);
        for (var step = 1; step <= 100; step++)
        {
            var alpha = CameraMath.ShipUpIndicatorAlpha(shipUp, step / 100f);
            Assert.True(shipUp ? alpha >= last : alpha <= last, $"turned back at step {step}");
            Assert.True(Math.Abs(alpha - last) < 0.02f, $"jumped at step {step}");
            last = alpha;
        }
        Assert.Equal(shipUp ? 1f : 0f, last);
    }

    // Over the top of a loop the nose points back the way the plane came. Steering about the level
    // camera's flipped heading reversed the pitch; the ship's own up keeps mouse up pulling the nose up.
    [Fact]
    public void OverTheTopMouseUpKeepsPullingTheNoseUp()
    {
        var hull = Attitude(120.0, 0.0);
        var flippedHeading = CameraMath.Flatten(hull.Forward, Up, Forward);
        CameraMath.CameraRelativeSteer(Mouse, Vector3D.Cross(flippedHeading, Up), Up, hull.Right, hull.Up, hull.Backward, out var levelRotation, out _);
        Assert.Equal(-Mouse.X, levelRotation.X, 4);

        var right = CameraMath.SteeringRight(hull.Forward, hull.Up, Forward);
        CameraMath.CameraRelativeSteer(Mouse, right, hull.Up, hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
        Assert.Equal(Mouse.X, rotation.X, 4);
        Assert.Equal(Mouse.Y, rotation.Y, 4);
        Assert.Equal(0f, roll, 4);
    }

    // Owner, 2026-12-13: in a hard turn the camera lags the hull, and a pull-up about the camera's
    // right rolled the ship. Pitching about the hull's level right keeps it a clean pull-up.
    [Theory]
    [InlineData(30.0)]
    [InlineData(-45.0)]
    public void PullUpInAHardTurnIgnoresCameraLag(double lagDeg)
    {
        var hull = MatrixD.Identity;
        var laggingHeading = CameraMath.Yaw(Forward, Up, (float)lagDeg);
        var pullUp = new Vector2(10f, 0f);

        CameraMath.CameraRelativeSteer(pullUp, Vector3D.Cross(laggingHeading, Up), Up, hull.Right, hull.Up, hull.Backward, out _, out var laggingRoll);
        Assert.True(Math.Abs(laggingRoll) > 0.5f, $"the lagging camera's right gave roll {laggingRoll}");

        var right = CameraMath.SteeringRight(hull.Forward, Up, laggingHeading);
        CameraMath.CameraRelativeSteer(pullUp, right, Up, hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
        Assert.Equal(pullUp.X, rotation.X, 4);
        Assert.Equal(0f, rotation.Y, 4);
        Assert.Equal(0f, roll, 4);
    }

    // In a loop the steering up is the ship's, and the level right is simply the ship's right.
    [Fact]
    public void SteeringRightInALoopIsTheShipsRight()
    {
        var hull = Attitude(120.0, 30.0);
        var right = CameraMath.SteeringRight(hull.Forward, hull.Up, Forward);
        Assert.True(Vector3D.Distance(hull.Right, right) < Eps);
    }

    [Fact]
    public void TopOfAnUprightBox() =>
        Assert.Equal(2.0, CameraMath.TopAlong(Up, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward, new Vector3(1, 2, 3)), 6);

    [Fact]
    public void TopOfABoxOnItsSide()
    {
        // Rotated 90 degrees about X: the box's backward axis now points up.
        var m = MatrixD.CreateRotationX(MathHelper.PiOver2);
        var top = CameraMath.TopAlong(Up, new Vector3D(0, 5, 0), m.Right, m.Up, m.Backward, new Vector3(1, 2, 3));
        Assert.Equal(8.0, top, 4);
    }

    // Owner, 2026-12-06: pivot height as a proportion of the grid, 0 = centre of mass, 1 = top.
    [Theory]
    [InlineData(0f, 1.0)]
    [InlineData(0.5f, 2.0)]
    [InlineData(1f, 3.0)]
    [InlineData(1.5f, 4.0)]
    public void PivotLevelScalesFromCentreOfMassToTop(float level, double expectedY) =>
        Assert.Equal(new Vector3D(4, expectedY, 7), CameraMath.Pivot(new Vector3D(4, 1, 7), Up, 3.0, level));

    [Fact]
    public void PivotNeverDropsBelowTheCentreOfMass()
    {
        var pivot = CameraMath.Pivot(new Vector3D(0, 5, 0), Up, 2.0, 1f);
        Assert.Equal(5.0, pivot.Y, 6);
    }

    [Fact]
    public void FloorRaisesALowCamera()
    {
        var center = new Vector3D(0, -1000, 0);
        var raised = CameraMath.RaiseAboveGround(new Vector3D(0, 1, 0), center, 1000, 2.5f);
        Assert.Equal(2.5, raised.Y, 6);
        Assert.Equal(0.0, raised.X, 6);
    }

    [Fact]
    public void FloorKeepsAHighCamera()
    {
        var position = new Vector3D(3, 40, -2);
        Assert.Equal(position, CameraMath.RaiseAboveGround(position, new Vector3D(0, -1000, 0), 1000, 2.5f));
    }

    [Fact]
    public void FloorRaisesAlongThePlanetRadius()
    {
        var position = new Vector3D(600, 790, 0);
        var raised = CameraMath.RaiseAboveGround(position, Vector3D.Zero, 1000, 3f);
        Assert.Equal(1003.0, raised.Length(), 6);
        Assert.Equal(0.0, Vector3D.Distance(Vector3D.Normalize(position), Vector3D.Normalize(raised)), 6);
    }

    [Fact]
    public void FlattenDropsTheUpComponent()
    {
        var flat = CameraMath.Flatten(new Vector3D(0, 5, -1), Up, Vector3D.Right);
        Assert.True(Vector3D.Distance(Forward, flat) < Eps);
    }

    [Fact]
    public void FlattenFallsBackWhenStraightUp()
    {
        var flat = CameraMath.Flatten(Up, Up, Vector3D.Left);
        Assert.True(Vector3D.Distance(Vector3D.Left, flat) < Eps);
    }

    [Fact]
    public void PositiveYawTurnsLeft()
    {
        var turned = CameraMath.Yaw(Forward, Up, 90f);
        Assert.True(Vector3D.Distance(Vector3D.Left, turned) < Eps);
    }

    // Owner, 2026-12-07: a hard cut between the ship's up and gravity's up, with a hold so a grid
    // skimming one level doesn't flicker.
    private static bool RunLatch(ref CameraMath.UpLatch latch, float gravityG, int frames)
    {
        var cut = false;
        for (var i = 0; i < frames; i++)
            cut |= CameraMath.UpdateLatch(ref latch, gravityG, 0.05f, 0.25f, 1f / 60f, 0.5f);
        return cut;
    }

    [Theory]
    [InlineData(0.1f, false)]
    [InlineData(0.2f, true)]
    public void FreshLatchPicksByTheMidpoint(float gravityG, bool gravity) =>
        Assert.Equal(gravity, CameraMath.FreshLatch(gravityG, 0.05f, 0.25f).Gravity);

    [Fact]
    public void LatchCutsToGravityAfterTheHold()
    {
        var latch = CameraMath.FreshLatch(0f, 0.05f, 0.25f);
        Assert.False(RunLatch(ref latch, 0.3f, 29));
        Assert.False(latch.Gravity);
        Assert.True(RunLatch(ref latch, 0.3f, 1));
        Assert.True(latch.Gravity);
    }

    [Fact]
    public void LatchHoldsInsideTheBand()
    {
        // Between the two levels the latch keeps whichever up it had.
        var space = CameraMath.FreshLatch(0f, 0.05f, 0.25f);
        var planet = CameraMath.FreshLatch(1f, 0.05f, 0.25f);
        Assert.False(RunLatch(ref space, 0.15f, 600));
        Assert.False(RunLatch(ref planet, 0.15f, 600));
        Assert.False(space.Gravity);
        Assert.True(planet.Gravity);
    }

    // Owner, 2026-12-07: the instant cut yanked the camera; it eases from the old up to the new.
    [Theory]
    [InlineData(90.0)]
    [InlineData(180.0)]
    public void CutEasesFromOldUpToNewUp(double degrees)
    {
        var oldUp = Vector3D.TransformNormal(Up, MatrixD.CreateRotationZ(MathHelper.ToRadians(degrees)));
        CameraMath.CutArc(oldUp, Up, Forward, out var axis, out var angle);
        Assert.True(Vector3D.Distance(oldUp, CameraMath.EaseUp(Up, axis, angle, 0f)) < 1e-6);
        Assert.True(Vector3D.Distance(Up, CameraMath.EaseUp(Up, axis, angle, 1f)) < 1e-6);

        var last = CameraMath.EaseUp(Up, axis, angle, 0f);
        for (var frame = 1; frame <= 60; frame++)
        {
            var next = CameraMath.EaseUp(Up, axis, angle, frame / 60f);
            Assert.True(AngleDeg(last, next) < degrees / 60.0 * 1.6, $"step {frame}: {AngleDeg(last, next)}°");
            Assert.True(Math.Abs(Vector3D.Dot(next, Forward)) < 1e-6, "left the roll about the view");
            last = next;
        }
    }

    private static double AngleDeg(Vector3D a, Vector3D b) =>
        MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1.0, 1.0)));

    [Fact]
    public void BriefDipsDoNotCut()
    {
        // Skimming the level for under the hold, again and again, never cuts.
        var latch = CameraMath.FreshLatch(1f, 0.05f, 0.25f);
        for (var i = 0; i < 20; i++)
        {
            Assert.False(RunLatch(ref latch, 0.04f, 20));
            Assert.False(RunLatch(ref latch, 0.1f, 5));
        }

        Assert.True(latch.Gravity);
    }

    [Fact]
    public void HeadingTurnsWithUp()
    {
        // The ship pitches nose up 90 degrees in space: the level heading (forward) turns to the old up.
        var carried = CameraMath.CarryWithUp(Forward, Up, Vector3D.Backward);
        Assert.True(Vector3D.Distance(Up, carried) < Eps);
        Assert.Equal(Forward, CameraMath.CarryWithUp(Forward, Up, Up));
    }

    // Owner, 2026-12-06: World of Warships style ellipse orbit shaped by the grid.
    [Fact]
    public void EllipseIsFarBehindAndCloseAtTheSides()
    {
        Assert.Equal(50.0, CameraMath.EllipseRadius(Forward, Forward, Vector3D.Right, 50.0, 10.0, 1f), 6);
        Assert.Equal(10.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 1f), 6);
        var diagonal = CameraMath.EllipseRadius(Vector3D.Normalize(Forward + Vector3D.Right), Forward, Vector3D.Right, 50.0, 10.0, 1f);
        Assert.InRange(diagonal, 10.0, 50.0);
    }

    [Fact]
    public void EllipseShapeZeroIsACircle()
    {
        Assert.Equal(50.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 0f), 6);
        Assert.Equal(30.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 0.5f), 6);
    }

    [Fact]
    public void HalfSpanOfABoxTurnedSideways()
    {
        // A 10 x 2 x 40 box yawed 90 degrees: its 40 m length now lies along world X.
        var span = CameraMath.HalfSpanAlong(Vector3D.Right, Vector3D.Forward, Vector3D.Up, Vector3D.Right, new Vector3(5, 1, 20));
        Assert.Equal(20.0, span, 6);
    }

    // Return to center off keeps this angle and re-applies it with Yaw as the hull turns.
    [Theory]
    [InlineData(0f)]
    [InlineData(35f)]
    [InlineData(-120f)]
    [InlineData(179f)]
    public void YawBetweenUndoesYaw(float yaw) =>
        Assert.Equal(yaw, CameraMath.YawBetween(Forward, CameraMath.Yaw(Forward, Up, yaw), Up), 3);

    [Fact]
    public void DirectionAndPitchRoundTrip()
    {
        for (var p = -60f; p <= 85f; p += 5f)
            Assert.Equal(p, CameraMath.PitchOf(CameraMath.Direction(Forward, Up, p), Up), 3);
    }

    [Fact]
    public void ScrollUpZoomsInByOneStep() =>
        Assert.Equal(3f / CameraMath.ZoomStepPerNotch, CameraMath.Zoom(3f, CameraMath.WheelNotch, 1.5f, 8f), 5);

    [Fact]
    public void ScrollDownZoomsOutByOneStep() =>
        Assert.Equal(3f * CameraMath.ZoomStepPerNotch, CameraMath.Zoom(3f, -CameraMath.WheelNotch, 1.5f, 8f), 5);

    [Theory]
    [InlineData(1.6f, 10, 1.5f)]
    [InlineData(7.9f, -10, 8f)]
    public void ZoomStaysInRange(float zoom, int notches, float expected) =>
        Assert.Equal(expected, CameraMath.Zoom(zoom, notches * CameraMath.WheelNotch, 1.5f, 8f), 5);

    // The camera's world matrix: looking along heading at a pitch, with no roll against gravity.
    private static MatrixD View(float pitchDeg)
    {
        var look = CameraMath.Direction(Forward, Up, pitchDeg);
        return MatrixD.CreateWorld(Vector3D.Zero, look, Vector3D.Normalize(Up - look * Vector3D.Dot(Up, look)));
    }

    // MyGuiScreenHudSpace.DrawArtificialHorizonAndAltitude: the line's angle on screen, PI/2 when level.
    private static double HorizonTilt(MatrixD m) => Math.Atan2(Vector3D.Dot(m.Up, Up), Vector3D.Dot(m.Right, Up));

    // The same method's drop from the crosshair, as a share of 0.45 x viewport height (third person).
    private static double HorizonDrop(MatrixD m) => Vector3D.Dot(m.Forward, Up);

    // Owner, 2026-12-07: the line moves with the vehicle's pitch as vanilla's does, whatever the camera does.
    [Theory]
    [InlineData(0f, -15f, 0.0)]
    [InlineData(0f, 60f, 0.0)]
    [InlineData(0f, -60f, 0.0)]
    [InlineData(30f, -15f, 0.5)]
    [InlineData(30f, 80f, 0.5)]
    [InlineData(-30f, 10f, -0.5)]
    [InlineData(90f, 0f, 1.0)]
    [InlineData(-90f, 45f, -1.0)]
    public void HorizonDropFollowsTheHullsPitch(float hullPitch, float viewPitch, double expected)
    {
        var hullForward = CameraMath.Direction(Forward, Up, hullPitch);
        Assert.Equal(expected, HorizonDrop(CameraMath.HorizonMatrix(View(viewPitch), hullForward)), 5);
    }

    // With the nose level the drop is zero, so the line sits on the crosshair, where vanilla's does.
    [Fact]
    public void LevelNosePutsTheHorizonOnTheCrosshair()
    {
        var hullForward = CameraMath.Yaw(Forward, Up, 40f);
        Assert.Equal(0.0, HorizonDrop(CameraMath.HorizonMatrix(View(-15f), hullForward)), 6);
    }

    // The tilt comes from the view, so the line stays level however the hull rolls or pitches (K24).
    [Theory]
    [InlineData(0f, -15f)]
    [InlineData(45f, 60f)]
    [InlineData(-70f, -40f)]
    [InlineData(85f, 85f)]
    public void HorizonStaysLevelWhateverTheHullDoes(float hullPitch, float viewPitch)
    {
        var hullForward = CameraMath.Direction(CameraMath.Yaw(Forward, Up, 25f), Up, hullPitch);
        Assert.Equal(Math.PI / 2, HorizonTilt(CameraMath.HorizonMatrix(View(viewPitch), hullForward)), 5);
    }

    [Fact]
    public void NoLagSnaps() => Assert.Equal(1f, CameraMath.Follow(1f / 60f, 0f));

    [Fact]
    public void LagClosesPartOfTheGap()
    {
        var follow = CameraMath.Follow(1f / 60f, 0.12f);
        Assert.InRange(follow, 0.1f, 0.15f);
    }
}
