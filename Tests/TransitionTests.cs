using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the switch into and out of the loop view was jarring, and with a low look limit
// the camera locked, then whipped down and inverted. Modelled flights (Flights) run through CameraRig
// at 60 fps on a planet in free look on Alt with Alt released, as ShipCamera feeds it, at pulls of 120
// and 180 degrees a second and six look limit settings. Speeds are degrees a second.
public class TransitionTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3D GravityUp = Vector3D.Up;

    internal sealed class Run
    {
        public readonly CameraRig Rig = new CameraRig();
        public readonly List<MatrixD> Views = new List<MatrixD>();
        public readonly List<MatrixD> Hulls = new List<MatrixD>();
        public readonly List<float> Shares = new List<float>();
        public readonly List<int> Entries = new List<int>();
        public readonly List<int> Exits = new List<int>();
        public readonly List<bool> Levels = new List<bool>();
        // The mouse's pitch axis (CameraMath.SteeringRight on the rig's steering heading and up).
        public readonly List<Vector3D> Steering = new List<Vector3D>();

        public Vector3D CameraSpin(int k) => k < 1 ? Vector3D.Zero : Spin(Views[k - 1], Views[k]);

        public Vector3D HullSpin(int k) => k < 1 ? Vector3D.Zero : Spin(Hulls[k - 1], Hulls[k]);

        // The largest change in the camera's spin in one frame.
        public double MostChange()
        {
            var most = 0.0;
            for (var k = 2; k < Views.Count; k++)
                most = Math.Max(most, (CameraSpin(k) - CameraSpin(k - 1)).Length());
            return most;
        }

        // The same for the plane: its own jerks.
        public double PlaneChange()
        {
            var most = 0.0;
            for (var k = 2; k < Hulls.Count; k++)
                most = Math.Max(most, (HullSpin(k) - HullSpin(k - 1)).Length());
            return most;
        }

        public double MostSpeed(int from = 1, int to = int.MaxValue)
        {
            var most = 0.0;
            for (var k = Math.Max(1, from); k < Math.Min(Views.Count, to); k++)
                most = Math.Max(most, CameraSpin(k).Length());
            return most;
        }

        public double MostPlaneSpeed(int from = 1, int to = int.MaxValue)
        {
            var most = 0.0;
            for (var k = Math.Max(1, from); k < Math.Min(Hulls.Count, to); k++)
                most = Math.Max(most, HullSpin(k).Length());
            return most;
        }

        // The camera's spin about the plane's up axis, less the plane's own: a sideways swing.
        public double MostSide()
        {
            var most = 0.0;
            for (var k = 1; k < Views.Count; k++)
                most = Math.Max(most, Math.Abs(Vector3D.Dot(CameraSpin(k) - HullSpin(k), Hulls[k].Up)));
            return most;
        }
    }

    internal static Run Fly(IEnumerable<MatrixD> flight, float min = -60f, float max = 85f,
        Func<int, CameraRig.Input, CameraRig.Input> adjust = null)
    {
        var run = new Run();
        var settings = new CameraRig.Settings { PitchMin = min, PitchMax = max, ChasePitch = -15f, ReturnToCenter = true };
        var frame = 0;
        var was = false;
        foreach (var hull in flight)
        {
            var input = new CameraRig.Input
            {
                Hull = hull,
                OnPlanet = true,
                GravityUp = GravityUp,
                Chasing = true,
                Settings = settings,
                Fresh = frame == 0,
                Take = frame == 0,
            };
            if (adjust != null)
                input = adjust(frame, input);
            run.Rig.Step(input, Dt);
            if (run.Rig.Maneuver != was)
                (run.Rig.Maneuver ? run.Entries : run.Exits).Add(frame);
            was = run.Rig.Maneuver;

            var look = CameraMath.Direction(run.Rig.Heading, run.Rig.Up, run.Rig.Pitch);
            var viewUp = Vector3D.Normalize(run.Rig.Up - look * Vector3D.Dot(run.Rig.Up, look));
            run.Views.Add(MatrixD.CreateWorld(Vector3D.Zero, look, viewUp));
            run.Hulls.Add(hull);
            run.Shares.Add(run.Rig.ShipShare);
            run.Levels.Add(run.Rig.Level);
            run.Steering.Add(CameraMath.SteeringRight(run.Rig.SteeringHeading(hull), run.Rig.Up, run.Rig.Heading));
            frame++;
        }

        return run;
    }

    internal static Vector3D Spin(MatrixD from, MatrixD to)
    {
        var turn = QuaternionD.CreateFromRotationMatrix(MatrixD.Transpose(from.GetOrientation()) * to.GetOrientation());
        turn.Normalize();
        if (turn.W < 0.0)
            turn = -turn;
        var sin = Math.Sqrt(turn.X * turn.X + turn.Y * turn.Y + turn.Z * turn.Z);
        if (sin < 1e-12)
            return Vector3D.Zero;
        return new Vector3D(turn.X, turn.Y, turn.Z) / sin * MathHelper.ToDegrees(2.0 * Math.Atan2(sin, turn.W)) / Dt;
    }

    internal static IEnumerable<MatrixD> Flight(string name, double pull) => name switch
    {
        "loop" => Flights.Loop(pull),
        "loop banked 15" => Flights.Loop(pull, 15.0),
        "dive" => Flights.Dive(pull),
        "dive banked 10" => Flights.Dive(pull, 10.0),
        "split-S" => Flights.SplitS(pull),
        "split-S rolled 165" => Flights.SplitS(pull, 165.0),
        _ => throw new ArgumentException(name),
    };

    public sealed class Peak
    {
        public readonly string Name;
        public readonly double Pull;
        public readonly float Min;
        public readonly float Max;
        public readonly double Change;
        public readonly double Side;
        public readonly double Speed;

        public Peak(string name, double pull, float min, float max, double change, double side, double speed)
        {
            Name = name;
            Pull = pull;
            Min = min;
            Max = max;
            Change = change;
            Side = side;
            Speed = speed;
        }

        public override string ToString() => $"{Name} {Pull} {Min}/{Max}";
    }

    // The simulation's peaks on 2026-12-13 (the camera's largest one-frame change of spin, its
    // largest sideways spin against the plane, its top speed), per flight, pull and look limits
    // (down/up). The tests allow PeakMargin above each, plus one degree a second.
    private const double PeakMargin = 0.1;

    internal static readonly Peak[] Peaks =
    {
        new Peak("loop", 120, -60f, 85f, 11.1, 0.0, 181),
        new Peak("loop", 120, -30f, 85f, 11.0, 0.0, 192),
        new Peak("loop", 120, -20f, 85f, 11.0, 0.0, 200),
        new Peak("loop", 120, -60f, 45f, 10.5, 0.0, 197),
        new Peak("loop", 120, -60f, 20f, 12.8, 0.0, 225),
        new Peak("loop", 120, -20f, 20f, 14.5, 0.0, 245),
        new Peak("loop banked 15", 120, -60f, 85f, 10.5, 37.0, 197),
        new Peak("loop banked 15", 120, -30f, 85f, 11.6, 37.0, 208),
        new Peak("loop banked 15", 120, -20f, 85f, 12.2, 36.9, 216),
        new Peak("loop banked 15", 120, -60f, 45f, 12.1, 32.0, 215),
        new Peak("loop banked 15", 120, -60f, 20f, 14.4, 24.6, 245),
        new Peak("loop banked 15", 120, -20f, 20f, 16.0, 25.1, 266),
        new Peak("dive", 120, -60f, 85f, 7.2, 0.0, 117),
        new Peak("dive", 120, -30f, 85f, 13.4, 0.0, 120),
        new Peak("dive", 120, -20f, 85f, 12.3, 0.0, 120),
        new Peak("dive", 120, -60f, 45f, 7.2, 0.0, 117),
        new Peak("dive", 120, -60f, 20f, 7.2, 0.0, 117),
        new Peak("dive", 120, -20f, 20f, 12.0, 0.0, 120),
        new Peak("dive banked 10", 120, -60f, 85f, 7.1, 16.1, 117),
        new Peak("dive banked 10", 120, -30f, 85f, 12.8, 13.8, 119),
        new Peak("dive banked 10", 120, -20f, 85f, 11.2, 16.9, 118),
        new Peak("dive banked 10", 120, -60f, 45f, 7.1, 16.1, 117),
        new Peak("dive banked 10", 120, -60f, 20f, 7.1, 16.1, 117),
        new Peak("dive banked 10", 120, -20f, 20f, 11.0, 16.9, 118),
        new Peak("split-S", 120, -60f, 85f, 20.1, 70.0, 102),
        new Peak("split-S", 120, -30f, 85f, 21.7, 70.4, 111),
        new Peak("split-S", 120, -20f, 85f, 22.0, 70.5, 116),
        new Peak("split-S", 120, -60f, 45f, 20.1, 70.0, 102),
        new Peak("split-S", 120, -60f, 20f, 20.1, 70.0, 102),
        new Peak("split-S", 120, -20f, 20f, 22.0, 70.5, 116),
        new Peak("split-S rolled 165", 120, -60f, 85f, 17.3, 69.0, 110),
        new Peak("split-S rolled 165", 120, -30f, 85f, 17.1, 84.6, 122),
        new Peak("split-S rolled 165", 120, -20f, 85f, 16.4, 96.2, 134),
        new Peak("split-S rolled 165", 120, -60f, 45f, 17.3, 69.0, 110),
        new Peak("split-S rolled 165", 120, -60f, 20f, 17.3, 69.0, 110),
        new Peak("split-S rolled 165", 120, -20f, 20f, 16.4, 96.2, 134),
        new Peak("loop", 180, -60f, 85f, 15.4, 0.0, 272),
        new Peak("loop", 180, -30f, 85f, 15.5, 0.0, 292),
        new Peak("loop", 180, -20f, 85f, 16.2, 0.0, 301),
        new Peak("loop", 180, -60f, 45f, 15.1, 0.0, 287),
        new Peak("loop", 180, -60f, 20f, 17.4, 0.0, 314),
        new Peak("loop", 180, -20f, 20f, 20.0, 0.0, 345),
        new Peak("loop banked 15", 180, -60f, 85f, 15.1, 45.4, 286),
        new Peak("loop banked 15", 180, -30f, 85f, 17.0, 45.4, 308),
        new Peak("loop banked 15", 180, -20f, 85f, 17.7, 45.4, 316),
        new Peak("loop banked 15", 180, -60f, 45f, 16.6, 39.0, 304),
        new Peak("loop banked 15", 180, -60f, 20f, 18.8, 26.3, 331),
        new Peak("loop banked 15", 180, -20f, 20f, 21.5, 30.3, 363),
        new Peak("dive", 180, -60f, 85f, 10.2, 0.0, 138),
        new Peak("dive", 180, -30f, 85f, 16.5, 0.0, 111),
        new Peak("dive", 180, -20f, 85f, 15.2, 0.0, 105),
        new Peak("dive", 180, -60f, 45f, 10.2, 0.0, 138),
        new Peak("dive", 180, -60f, 20f, 10.3, 0.0, 138),
        new Peak("dive", 180, -20f, 20f, 14.9, 0.0, 105),
        new Peak("dive banked 10", 180, -60f, 85f, 9.8, 19.8, 135),
        new Peak("dive banked 10", 180, -30f, 85f, 15.8, 17.4, 104),
        new Peak("dive banked 10", 180, -20f, 85f, 14.4, 21.0, 98),
        new Peak("dive banked 10", 180, -60f, 45f, 9.8, 19.8, 135),
        new Peak("dive banked 10", 180, -60f, 20f, 9.8, 19.8, 135),
        new Peak("dive banked 10", 180, -20f, 20f, 14.2, 21.0, 98),
        new Peak("split-S", 180, -60f, 85f, 20.1, 70.4, 117),
        new Peak("split-S", 180, -30f, 85f, 21.6, 70.7, 103),
        new Peak("split-S", 180, -20f, 85f, 21.8, 70.9, 107),
        new Peak("split-S", 180, -60f, 45f, 20.1, 70.4, 117),
        new Peak("split-S", 180, -60f, 20f, 20.1, 70.4, 117),
        new Peak("split-S", 180, -20f, 20f, 21.8, 70.9, 107),
        new Peak("split-S rolled 165", 180, -60f, 85f, 17.2, 70.2, 127),
        new Peak("split-S rolled 165", 180, -30f, 85f, 16.9, 85.3, 111),
        new Peak("split-S rolled 165", 180, -20f, 85f, 17.1, 97.6, 120),
        new Peak("split-S rolled 165", 180, -60f, 45f, 17.2, 70.2, 127),
        new Peak("split-S rolled 165", 180, -60f, 20f, 17.2, 70.2, 127),
        new Peak("split-S rolled 165", 180, -20f, 20f, 17.1, 97.6, 120),
    };

    public static IEnumerable<object[]> AllPeaks() => Peaks.Select(p => new object[] { p });

    private static double Bound(double measured) => measured * (1.0 + PeakMargin) + 1.0;

    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void PeaksStayWithinTheSimulatedBounds(Peak peak)
    {
        var run = Fly(Flight(peak.Name, peak.Pull), peak.Min, peak.Max);
        Assert.True(run.MostChange() <= Bound(peak.Change), $"change {run.MostChange():F1}");
        Assert.True(run.MostSide() <= Bound(peak.Side), $"side {run.MostSide():F1}");
        Assert.True(run.MostSpeed() <= Bound(peak.Speed), $"speed {run.MostSpeed():F1}");
    }

    // The owner's targets (2026-12-13): the camera's spin never changes in one frame by more than
    // 15 degrees a second beyond the plane's own largest change (10 as its pull eases in), and the
    // loop view starts and ends once per flight.
    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void NoFlightJerksTheCamera(Peak peak)
    {
        var run = Fly(Flight(peak.Name, peak.Pull), peak.Min, peak.Max);
        Assert.True(run.MostChange() <= run.PlaneChange() + 15.0, $"change {run.MostChange():F1}");
        Assert.Single(run.Entries);
        Assert.Single(run.Exits);
    }

    // After a split-S (clean or rolled 165) the camera turns no faster than 1.3 times the plane does
    // over the same 70 frames from the end of the loop view.
    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void SplitSExitKeepsUpWithThePlane(Peak peak)
    {
        if (!peak.Name.StartsWith("split-S"))
            return;

        var run = Fly(Flight(peak.Name, peak.Pull), peak.Min, peak.Max);
        var exit = run.Exits[0];
        Assert.True(run.MostSpeed(exit, exit + 70) <= 1.3 * run.MostPlaneSpeed(exit, exit + 70),
            $"{run.MostSpeed(exit, exit + 70):F0} against {run.MostPlaneSpeed(exit, exit + 70):F0}");
    }
}
