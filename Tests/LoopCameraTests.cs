using System;
using System.Collections.Generic;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the camera jerked at the end of the turn into a loop and at the start of the turn
// out of it. A plane flies a backward loop at 60 fps; the camera runs the steps of ShipCamera.Tick and
// Aim (chase on, Alt released, default settings) with the real CameraMath calls. "Change" is how much
// the camera's turning speed changes in one frame, in degrees per second.
public class LoopCameraTests
{
    private const float Dt = 1f / 60f;
    private const float ChaseRate = 6f;       // ShipCamera.ChaseRate
    private const float ChasePitch = -15f;    // Config defaults
    private const float PitchMin = -60f;
    private const float PitchMax = 85f;
    private const double RampSeconds = 0.3;
    private static readonly Vector3D GravityUp = Vector3D.Up;

    private sealed class Run
    {
        public readonly List<double> Speed = new List<double>();
        public int EntryEnd = -1;
        public int ExitStart = -1;

        // The biggest change in the camera's turning speed in the frames around a moment.
        public double ChangeAround(int frame)
        {
            var most = 0.0;
            for (var k = Math.Max(1, frame - 2); k <= Math.Min(Speed.Count - 1, frame + 2); k++)
                most = Math.Max(most, Math.Abs(Speed[k] - Speed[k - 1]));
            return most;
        }

        public double MostChange()
        {
            var most = 0.0;
            for (var k = 2; k < Speed.Count; k++)
                most = Math.Max(most, Math.Abs(Speed[k] - Speed[k - 1]));
            return most;
        }

        public double MostSpeed()
        {
            var most = 0.0;
            for (var k = 1; k < Speed.Count; k++)
                most = Math.Max(most, Speed[k]);
            return most;
        }
    }

    // A pure-pitch backward loop: the pull eases in over 0.3 s, holds pullDeg a second for a full
    // turn, eases out, then the plane flies level until the camera has settled.
    private static Run Loop(double pullDeg, bool carry)
    {
        var run = new Run();
        var noseAngle = 0.0;
        var rate = 0.0;
        var lastHull = MatrixD.Identity;
        var heading = lastHull.Forward;
        var up = GravityUp;
        var pitch = ChasePitch;
        var maneuver = false;
        var gravityUpUsed = true;
        var cutAxis = Vector3D.Zero;
        var cutAngle = 0.0;
        var cutLength = 1f;
        var cutElapsed = cutLength;
        var lastView = View(heading, up, pitch);

        for (var frame = 1; frame < 60 * 6; frame++)
        {
            var t = frame * Dt;
            var pullingOut = noseAngle >= 360.0 - pullDeg * RampSeconds / 2.0;
            rate = pullingOut
                ? Math.Max(0.0, rate - pullDeg * Dt / RampSeconds)
                : Math.Min(pullDeg, pullDeg * t / RampSeconds);
            noseAngle += rate * Dt;
            var hull = MatrixD.CreateRotationX(MathHelper.ToRadians(noseAngle));

            // ShipCamera.Tick and UpFor.
            var lastUp = up;
            maneuver = CameraMath.Maneuvering(hull.Up, hull.Forward, GravityUp, maneuver);
            var useGravity = !maneuver;
            var cut = useGravity != gravityUpUsed;
            gravityUpUsed = useGravity;
            up = useGravity ? GravityUp : hull.Up;
            if (cut)
            {
                CameraMath.CutArc(lastUp, up, CameraMath.Direction(heading, lastUp, pitch), out cutAxis, out cutAngle);
                cutLength = CameraMath.ManeuverCutSeconds;
                cutElapsed = 0f;
                if (!maneuver)
                    run.ExitStart = run.Speed.Count;
            }

            var easing = cutElapsed < cutLength;
            if (easing)
            {
                cutElapsed += Dt;
                up = CameraMath.EaseUp(up, cutAxis, cutAngle, cutElapsed / cutLength);
                var share = carry ? CameraMath.ManeuverCarry(cutElapsed / cutLength, maneuver) : 0f;
                CameraMath.KeepLook(ref heading, ref pitch, lastUp, up, lastHull, hull, share);
            }
            else
            {
                if (maneuver && run.EntryEnd < 0 && cutAngle > 0.0)
                    run.EntryEnd = run.Speed.Count;
                heading = CameraMath.CarryWithUp(heading, lastUp, up);
            }

            lastHull = hull;
            float? progress = easing ? cutElapsed / cutLength : null;

            // ShipCamera.Aim, Alt released.
            heading = CameraMath.Flatten(heading, up, heading);
            var hullHeading = progress is float p
                ? CameraMath.CutHeading(hull.Forward, up, cutAxis, cutAngle, p, heading)
                : CameraMath.Flatten(hull.Forward, up, heading);
            var chasePitch = CameraMath.PitchOf(hull.Forward, up) + ChasePitch;
            var follow = CameraMath.Follow(Dt, 1f / ChaseRate);
            heading = CameraMath.Flatten(Vector3D.Lerp(heading, hullHeading, follow), up, heading);
            pitch += (chasePitch - pitch) * follow;
            pitch = CameraMath.ClampPitch(pitch, PitchMin, PitchMax);

            var view = View(heading, up, pitch);
            run.Speed.Add(TurnDegrees(lastView, view) / Dt);
            lastView = view;
        }

        return run;
    }

    // Without the carry the look jumps from still to rigid at the end of the turn in, and back at the
    // start of the turn out: the camera's spin steps by most of the pull in one frame (163 and 168
    // degrees per second at a 180 pull, 81 at 90). This pins that the simulation shows the jerk.
    [Theory]
    [InlineData(180.0, 150.0)]
    [InlineData(90.0, 75.0)]
    public void WithoutTheCarryTheLoopTurnJerks(double pullDeg, double atLeast)
    {
        var run = Loop(pullDeg, carry: false);
        Assert.True(run.ChangeAround(run.EntryEnd) > atLeast);
        Assert.True(run.ChangeAround(run.ExitStart) > atLeast);
    }

    [Theory]
    [InlineData(180.0)]
    [InlineData(90.0)]
    public void LoopTurnEndsWithoutAJerk(double pullDeg)
    {
        var run = Loop(pullDeg, carry: true);
        Assert.True(run.EntryEnd > 0 && run.ExitStart > run.EntryEnd);
        Assert.True(run.ChangeAround(run.EntryEnd) < 3.0, $"entry end {run.ChangeAround(run.EntryEnd):F1}");
        Assert.True(run.ChangeAround(run.ExitStart) < 3.0, $"exit start {run.ChangeAround(run.ExitStart):F1}");
    }

    // Over the whole loop the camera's spin never changes faster than the plane's own pull does
    // easing in, and never runs far ahead of the plane: no flip, no jump.
    [Theory]
    [InlineData(180.0)]
    [InlineData(90.0)]
    public void LoopCameraNeverFlipsOrJumps(double pullDeg)
    {
        var run = Loop(pullDeg, carry: true);
        var pullStep = pullDeg * Dt / RampSeconds;
        Assert.True(run.MostChange() <= pullStep + 0.5, $"most change {run.MostChange():F1}");
        Assert.True(run.MostSpeed() < pullDeg * 1.3, $"most speed {run.MostSpeed():F1}");
    }

    [Theory]
    [InlineData(0f, true, 0f)]
    [InlineData(0.5f, true, 0.5f)]
    [InlineData(1f, true, 1f)]
    [InlineData(0f, false, 1f)]
    [InlineData(1f, false, 0f)]
    [InlineData(1.5f, true, 1f)]
    public void CarryFollowsTheCutsSmoothstep(float progress, bool intoShipUp, float carry) =>
        Assert.Equal(carry, CameraMath.ManeuverCarry(progress, intoShipUp), 5);

    [Fact]
    public void TurnWithHullTakesTheGivenShareOfTheHullsTurn()
    {
        var lastHull = MatrixD.CreateRotationX(MathHelper.ToRadians(30.0)) * MatrixD.CreateTranslation(5, 6, 7);
        var hull = MatrixD.CreateRotationX(MathHelper.ToRadians(50.0)) * MatrixD.CreateTranslation(8, 9, 10);
        var look = lastHull.Forward;

        Assert.Equal(look, CameraMath.TurnWithHull(look, lastHull, hull, 0f));
        Assert.True(Vector3D.Distance(hull.Forward, CameraMath.TurnWithHull(look, lastHull, hull, 1f)) < 1e-6);
        var half = CameraMath.TurnWithHull(look, lastHull, hull, 0.5f);
        Assert.Equal(10.0, MathHelper.ToDegrees(Math.Acos(Vector3D.Dot(look, half))), 4);
        Assert.Equal(10.0, MathHelper.ToDegrees(Math.Acos(Vector3D.Dot(half, hull.Forward))), 4);
    }
    // The camera's orientation, as ShipCamera.Place builds it.
    private static MatrixD View(Vector3D heading, Vector3D up, float pitch)
    {
        var look = CameraMath.Direction(heading, up, pitch);
        var viewUp = Vector3D.Normalize(up - look * Vector3D.Dot(up, look));
        return MatrixD.CreateWorld(Vector3D.Zero, look, viewUp);
    }

    private static double TurnDegrees(MatrixD from, MatrixD to)
    {
        var turn = QuaternionD.CreateFromRotationMatrix(MatrixD.Transpose(from) * to);
        turn.Normalize();
        return MathHelper.ToDegrees(2.0 * Math.Acos(Math.Min(1.0, Math.Abs(turn.W))));
    }
}
