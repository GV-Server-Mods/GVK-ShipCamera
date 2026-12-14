using System;
using System.Collections.Generic;
using ClientPlugin;
using VRageMath;

namespace GvkShipCamera.Tests;

// Modelled flights for the camera tests: the hull's pitch and roll rates slew to their targets at a fixed
// angular acceleration, as a plane's gyros would.
internal static class Flights
{
    private const float Dt = 1f / 60f;
    private const double Accel = 600.0;   // deg/s², a 0.3 s ramp to 180 deg/s
    private const int Frames = 60 * 7;

    private sealed class Plane
    {
        public MatrixD Hull;
        public double Pitch, Roll, Pitched, Rolled;

        public Plane(double bankDeg) =>
            Hull = MatrixD.CreateRotationZ(MathHelper.ToRadians(bankDeg));

        public MatrixD Fly(double pitchRate, double rollRate)
        {
            Pitch = Slew(Pitch, pitchRate);
            Roll = Slew(Roll, rollRate);
            Pitched += Pitch * Dt;
            Rolled += Roll * Dt;
            var turn = MatrixD.CreateFromAxisAngle(Hull.Right, MathHelper.ToRadians(Pitch * Dt))
                * MatrixD.CreateFromAxisAngle(Hull.Backward, MathHelper.ToRadians(Roll * Dt));
            var hull = Hull.GetOrientation() * turn;
            Hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Normalize(hull.Forward), Vector3D.Normalize(hull.Up));
            return Hull;
        }

        public double Nose => CameraMath.PitchOf(Hull.Forward, Vector3D.Up);

        private static double Slew(double rate, double target)
        {
            var step = Accel * Dt;
            return rate + Math.Max(-step, Math.Min(step, target - rate));
        }
    }

    // A backward loop: pull at pullDeg a second for a full turn, then level out.
    public static IEnumerable<MatrixD> Loop(double pullDeg, double bankDeg = 0.0)
    {
        var plane = new Plane(bankDeg);
        for (var i = 0; i < Frames; i++)
            yield return plane.Fly(plane.Pitched < 360.0 - pullDeg * pullDeg / (2 * Accel) ? pullDeg : 0.0, 0.0);
    }

    // A climb and back: pull up at pullDeg a second to 85 degrees nose up (into the loop view), hold
    // half a second, push back down to level at the same rate (out of it), then fly level a second.
    public static IEnumerable<MatrixD> Climb(double pullDeg)
    {
        var plane = new Plane(0.0);
        var stage = 0;
        var hold = 0;
        var frames = (int)((2.0 * 85.0 / pullDeg + 2.5) * 60.0);
        for (var i = 0; i < frames; i++)
        {
            double rate = 0.0;
            if (stage == 0)
            {
                rate = pullDeg;
                if (plane.Pitched >= 85.0 - pullDeg * pullDeg / (2 * Accel))
                    stage = 1;
            }
            else if (stage == 1)
            {
                if (++hold > 30)
                    stage = 2;
            }
            else if (stage == 2)
            {
                rate = -pullDeg;
                if (plane.Pitched <= pullDeg * pullDeg / (2 * Accel))
                    stage = 3;
            }

            yield return plane.Fly(stage == 1 || stage == 3 ? 0.0 : rate, 0.0);
        }
    }

    // A dive: push over to 85 degrees nose down, hold a moment, pull out to level.
    public static IEnumerable<MatrixD> Dive(double pullDeg, double bankDeg = 0.0)
    {
        var plane = new Plane(bankDeg);
        var stage = 0;
        var hold = 0;
        for (var i = 0; i < Frames; i++)
        {
            double rate = 0.0;
            if (stage == 0)
            {
                rate = -pullDeg;
                if (plane.Pitched <= -85.0 + pullDeg * pullDeg / (2 * Accel))
                    stage = 1;
            }
            else if (stage == 1)
            {
                if (++hold > 18)
                    stage = 2;
            }
            else if (stage == 2)
            {
                rate = pullDeg;
                if (plane.Pitched >= -pullDeg * pullDeg / (2 * Accel))
                    stage = 3;
            }

            yield return plane.Fly(stage == 1 || stage == 3 ? 0.0 : rate, 0.0);
        }
    }

    // A split-S flown slowly: roll inverted at rollRate, hold inverted for holdSeconds, then pull
    // through at pullDeg a second to level, and fly level a second.
    public static IEnumerable<MatrixD> SplitSHeld(double pullDeg, double rollRate = 180.0, double holdSeconds = 0.5)
    {
        var plane = new Plane(0.0);
        var stage = 0;
        var held = 0.0;
        var frames = (int)((180.0 / rollRate + holdSeconds + 180.0 / pullDeg + 2.0) * 60.0);
        for (var i = 0; i < frames; i++)
        {
            if (stage == 0 && plane.Rolled >= 180.0 - rollRate * rollRate / (2 * Accel))
                stage = 1;
            if (stage == 1 && (held += Dt) >= holdSeconds)
                stage = 2;
            if (stage == 2 && plane.Pitched >= 180.0 - pullDeg * pullDeg / (2 * Accel))
                stage = 3;
            yield return plane.Fly(stage == 2 ? pullDeg : 0.0, stage == 0 ? rollRate : 0.0);
        }
    }

    // A barrel roll from level: turns full rolls at rollRate with the nose pitching at pitchRate
    // (degrees a second about the wings, negative a push) the whole time, then level flight a second.
    public static IEnumerable<MatrixD> BarrelRoll(double rollRate, double pitchRate, double turns = 1.0)
    {
        var plane = new Plane(0.0);
        var stage = 0;
        var frames = (int)((360.0 * turns / rollRate + 1.5) * 60.0);
        for (var i = 0; i < frames; i++)
        {
            if (stage == 0 && plane.Rolled >= 360.0 * turns - rollRate * rollRate / (2 * Accel))
                stage = 1;
            yield return plane.Fly(stage == 0 ? pitchRate : 0.0, stage == 0 ? rollRate : 0.0);
        }
    }

    // An Immelmann: half a loop at pullDeg a second, then a half roll upright at the top, then level.
    public static IEnumerable<MatrixD> Immelmann(double pullDeg)
    {
        var plane = new Plane(0.0);
        var stage = 0;
        var frames = (int)((180.0 / pullDeg + 1.0 + 2.0) * 60.0);
        for (var i = 0; i < frames; i++)
        {
            if (stage == 0 && plane.Pitched >= 180.0 - pullDeg * pullDeg / (2 * Accel))
                stage = 1;
            if (stage == 1 && plane.Rolled >= 180.0 - 180.0 * 180.0 / (2 * Accel))
                stage = 2;
            yield return plane.Fly(stage == 0 ? pullDeg : 0.0, stage == 1 ? 180.0 : 0.0);
        }
    }

    // A split-S: roll inverted (rollDeg, 180 for a clean one), then pull through to level.
    public static IEnumerable<MatrixD> SplitS(double pullDeg, double rollDeg = 180.0)
    {
        var plane = new Plane(0.0);
        var stage = 0;
        for (var i = 0; i < Frames; i++)
        {
            if (stage == 0 && plane.Rolled >= rollDeg - 180.0 * 180.0 / (2 * Accel))
                stage = 1;
            if (stage == 1 && plane.Pitched >= 180.0 - pullDeg * pullDeg / (2 * Accel))
                stage = 2;
            yield return plane.Fly(stage == 1 ? pullDeg : 0.0, stage == 0 ? 180.0 : 0.0);
        }
    }
}
