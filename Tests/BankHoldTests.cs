using System;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: a fast pitch and yaw flick with camera-relative steering left the ship badly
// banked. A small flight model with the game's own steering limits checks the bank hold.
public class BankHoldTests
{
    private readonly ITestOutputHelper output;

    public BankHoldTests(ITestOutputHelper output) => this.output = output;

    private static readonly Vector3D Up = Vector3D.Up;
    private const double Dt = 1.0 / 60.0;

    // The ship's response, as the game works it out each frame:
    // - MyShipController.MoveAndRotate: rotation / 20 kept inside a circle of 1, roll * 0.2, torque
    //   about Right, Up and Backward negated.
    // - MyGridGyroSystem.UpdateGyros: each axis clamped to 1 and scaled by its inertia, so every axis
    //   gets fullAcceleration at full input; on an axis whose spin has another sign than the input
    //   (no input included) it brakes by spin * 5 (small grid) * 0.93, capped at 5 * 0.93 * force / inertia.
    // - Havok's default angular damping of 0.1 per second (MyPerGameSettings.DefaultAngularDamping),
    //   and the small-grid spin limit.
    // The plane's roll inertia is 0.4 of its pitch and yaw inertia.
    private sealed class Flight
    {
        private static readonly Vector3D Inertia = new Vector3D(1.0, 1.0, 0.4);
        // Small grids spin at most 360 degrees a second (Environment.sbc SmallShipMaxAngularSpeed).
        private const double MaxSpin = 2.0 * Math.PI;
        private readonly double fullAcceleration;
        public MatrixD Hull;
        public Vector3D Spin;

        public Flight(double noseUpDeg, double fullAcceleration)
        {
            this.fullAcceleration = fullAcceleration;
            Hull = MatrixD.CreateRotationX(MathHelper.ToRadians(noseUpDeg));
        }

        public double BankDeg => MathHelper.ToDegrees(CameraMath.Bank(Hull.Right, Up));
        public double NoseDeg => CameraMath.PitchOf(Hull.Forward, Up);
        public Vector3D Heading => CameraMath.Flatten(Hull.Forward, Up, Vector3D.Forward);

        public void Step(Vector2 rotation, float roll)
        {
            var pitchYaw = rotation / CameraMath.FullTorqueInput;
            if (pitchYaw.Length() > 1f)
                pitchYaw /= pitchYaw.Length();
            var input = new[] { -pitchYaw.X, -pitchYaw.Y, -roll * 0.2 };
            var axes = new[] { Hull.Right, Hull.Up, Hull.Backward };
            var inertia = new[] { Inertia.X, Inertia.Y, Inertia.Z };
            var largest = Math.Max(Math.Max(Inertia.X, Inertia.Y), Inertia.Z);
            var acceleration = Vector3D.Zero;
            for (var i = 0; i < 3; i++)
            {
                var control = MathHelper.Clamp(input[i], -1.0, 1.0);
                var spin = Vector3D.Dot(Spin, axes[i]);
                var a = control * fullAcceleration;
                if (Math.Sign(spin) != Math.Sign(control))
                {
                    var cap = 5.0 * 0.93 * fullAcceleration * largest / inertia[i];
                    a += MathHelper.Clamp(-spin * 5.0 * 0.93, -cap, cap);
                }
                acceleration += axes[i] * a;
            }

            Spin = (Spin + acceleration * Dt) / (1.0 + Dt * 0.1);
            if (Spin.Length() > MaxSpin)
                Spin *= MaxSpin / Spin.Length();
            var angle = Spin.Length() * Dt;
            if (angle > 0.0)
            {
                var translation = Hull.Translation;
                Hull = MatrixD.Normalize(Hull * MatrixD.CreateFromAxisAngle(Vector3D.Normalize(Spin), angle));
                Hull.Translation = translation;
            }
        }
    }

    // Free look on Alt on a planet: camera-relative steering with gravity's up, as SteerFromCamera
    // does, plus the bank hold as ShipCamera.HoldBank runs it. The mouse moves for flickFrames, then
    // stops; Q/E roll is held for rollFrames.
    private static Flight Fly(double noseUpDeg, Vector2 mouse, int flickFrames, double fullAcceleration, bool hold,
        float rollKeys = 0f, int rollFrames = 0, double seconds = 3.0)
    {
        var flight = new Flight(noseUpDeg, fullAcceleration);
        double? bankStart = null;
        var lastSteer = int.MinValue / 2;
        for (var frame = 0; frame < (int)(seconds * 60); frame++)
        {
            var m = frame < flickFrames ? mouse : Vector2.Zero;
            var keys = frame < rollFrames ? rollKeys : 0f;
            var steering = m != Vector2.Zero;
            var rotation = Vector2.Zero;
            var roll = keys;
            var hull = flight.Hull;
            if (steering)
            {
                var right = CameraMath.SteeringRight(hull.Forward, Up, Vector3D.Forward);
                CameraMath.CameraRelativeSteer(m, right, Up, hull.Right, hull.Up, hull.Backward, out rotation, out var steerRoll);
                roll += steerRoll;
                lastSteer = frame;
            }

            if (hold && CameraMath.BankHoldActive(keys != 0f, steering || bankStart.HasValue, (float)((frame - lastSteer) * Dt)))
            {
                var bank = CameraMath.Bank(hull.Right, Up);
                bankStart ??= bank;
                var turn = CameraMath.BankHoldTurn(hull.Right, Up, flight.Spin, bank - bankStart.Value, fullAcceleration);
                CameraMath.AddTurn(turn, hull.Right, hull.Up, hull.Backward, !steering, ref rotation, ref roll);
            }
            else
                bankStart = null;

            flight.Step(rotation, roll);
        }

        return flight;
    }

    // A fast flick: the mouse far past full torque on both axes for half a second, on a light fighter
    // whose gyros give 6 rad/s² at full input.
    private static readonly Vector2 Flick = new Vector2(60f, 60f);

    [Theory]
    [InlineData(20.0)]
    [InlineData(45.0)]
    [InlineData(70.0)]
    public void FastPitchAndYawFlickKeepsTheWingsLevel(double noseUpDeg)
    {
        var before = Fly(noseUpDeg, Flick, 30, 6.0, hold: false).BankDeg;
        var after = Fly(noseUpDeg, Flick, 30, 6.0, hold: true).BankDeg;
        output.WriteLine($"nose {noseUpDeg}: bank after the flick {before:0.0} deg without the hold, {after:0.0} deg with it");
        Assert.True(Math.Abs(before) > 10.0, $"the flick should bank the ship without the hold, got {before:0.0}");
        Assert.True(Math.Abs(after) < 2.0, $"bank after the flick {after:0.0} deg");
    }

    // Lighter and heavier gyros, shorter flicks and other mixes: the bank stays within 2 degrees.
    [Theory]
    [InlineData(1.5, 30, 60f, -60f)]
    [InlineData(3.0, 15, 30f, 90f)]
    [InlineData(3.0, 30, -60f, 60f)]
    [InlineData(6.0, 15, 200f, 200f)]
    [InlineData(12.0, 15, 60f, 60f)]
    public void FlicksSettleLevelAcrossShips(double fullAcceleration, int frames, float pitch, float yaw)
    {
        foreach (var nose in new[] { 0.0, 20.0, 45.0, 70.0 })
        {
            var after = Fly(nose, new Vector2(pitch, yaw), frames, fullAcceleration, hold: true).BankDeg;
            Assert.True(Math.Abs(after) < 2.0, $"nose {nose}: bank {after:0.0} deg");
        }
    }

    // A gentle turn flies the same with the hold: heading and nose end within half a degree.
    [Fact]
    public void GentleTurnIsUnchanged()
    {
        var without = Fly(20.0, new Vector2(3f, 3f), 60, 3.0, hold: false);
        var with = Fly(20.0, new Vector2(3f, 3f), 60, 3.0, hold: true);
        var headingDiff = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(without.Heading, with.Heading), -1.0, 1.0)));
        Assert.True(headingDiff < 0.5, $"heading differs by {headingDiff:0.00} deg");
        Assert.Equal(without.NoseDeg, with.NoseDeg, 0);
        Assert.True(Math.Abs(with.BankDeg) <= Math.Abs(without.BankDeg) + 0.1);
    }

    // Q/E roll steps the hold aside: the ship rolls exactly as without it.
    [Fact]
    public void RollKeysAreUnchanged()
    {
        var without = Fly(10.0, new Vector2(10f, 10f), 20, 3.0, hold: false, rollKeys: 1f, rollFrames: 40);
        var with = Fly(10.0, new Vector2(10f, 10f), 20, 3.0, hold: true, rollKeys: 1f, rollFrames: 40);
        Assert.Equal(without.BankDeg, with.BankDeg, 3);
    }

    [Fact]
    public void SteadyLevelShipGetsNoHold() =>
        Assert.Equal(Vector3D.Zero, CameraMath.BankHoldTurn(Vector3D.Right, Up, Vector3D.Zero, 0.0, 6.0));

    [Fact]
    public void HoldNeverExceedsItsCap()
    {
        var turn = CameraMath.BankHoldTurn(Vector3D.Right, Up, new Vector3D(0, 0, 50), 1.0, 0.5);
        Assert.Equal(CameraMath.BankHoldCap, turn.Length(), 6);
    }

    // Wings near vertical: no level wing line, no hold. No gyros: no hold.
    [Fact]
    public void NoHoldOnAKnifeEdgeOrWithoutGyros()
    {
        Assert.Equal(Vector3D.Zero, CameraMath.BankHoldTurn(Up, Up, new Vector3D(0, 0, 1), 0.2, 6.0));
        Assert.Equal(Vector3D.Zero, CameraMath.BankHoldTurn(Vector3D.Right, Up, new Vector3D(0, 0, 1), 0.2, 0.0));
    }

    [Theory]
    [InlineData(false, true, 0.0f, true)]
    [InlineData(false, true, 0.6f, true)]
    [InlineData(false, true, 0.7f, false)]
    [InlineData(true, true, 0.0f, false)]
    [InlineData(false, false, 0.0f, false)]
    [InlineData(false, true, -0.1f, false)]
    [InlineData(false, true, -598.3f, false)]
    public void HoldRunsThroughTheTurnAndTheSettle(bool keysUsed, bool started, float seconds, bool active) =>
        Assert.Equal(active, CameraMath.BankHoldActive(keysUsed, started, seconds));

    // Review of PR #10, finding 3: a mouse turn begun just before a seat change (or leaving a world)
    // never rolls the next ship toward the old bank. ShipCamera forgets the hold on every seat change,
    // release and world unload.
    [Fact]
    public void ASeatChangeForgetsTheBank()
    {
        var hold = new CameraMath.BankHoldState();
        Assert.True(hold.Step(36000, true, false, 1f / 60f));
        hold.Start = 0.4;
        hold.Forget();
        Assert.False(hold.Pending);
        Assert.False(hold.Step(36010, false, false, 1f / 60f));
        Assert.False(hold.Pending);
    }

    // World A at frame 36000 with a turn just begun, then world B counting from frame 100 without a
    // reset: the time since the mouse is negative and the hold stops at once instead of running for
    // ten minutes.
    [Fact]
    public void ALowerFrameCountNeverHolds()
    {
        var hold = new CameraMath.BankHoldState();
        Assert.True(hold.Step(36000, true, false, 1f / 60f));
        hold.Start = 0.4;
        Assert.False(hold.Step(100, false, false, 1f / 60f));
        Assert.False(hold.Pending);
    }

    // A mouse turn, then Alt free look (or first person) for a few frames: no step runs then, and the
    // player may roll with Q/E. Back in the camera within the settle time, the old bank is forgotten.
    [Fact]
    public void AFrameWithoutAStepForgetsTheBank()
    {
        var hold = new CameraMath.BankHoldState();
        Assert.True(hold.Step(36000, true, false, 1f / 60f));
        hold.Start = 0.4;
        Assert.True(hold.Step(36001, false, false, 1f / 60f));
        Assert.True(hold.Pending);
        Assert.False(hold.Step(36005, false, false, 1f / 60f));
        Assert.False(hold.Pending);
    }

    // Two steps on one frame (a second MoveAndRotate call) keep the hold.
    [Fact]
    public void ASecondStepOnTheSameFrameKeepsTheBank()
    {
        var hold = new CameraMath.BankHoldState();
        Assert.True(hold.Step(36000, true, false, 1f / 60f));
        hold.Start = 0.4;
        Assert.True(hold.Step(36000, false, false, 1f / 60f));
        Assert.True(hold.Pending);
    }

    // MyGridGyroSystem never divides by less than 125000 kg m² of inertia.
    [Fact]
    public void FullAccelerationUsesTheGameInertiaFloor()
    {
        Assert.Equal(4.0, CameraMath.FullAcceleration(1e6, 250000.0), 6);
        Assert.Equal(8.0, CameraMath.FullAcceleration(1e6, 50000.0), 6);
    }
}
