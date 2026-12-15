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
        // The mouse's pitch axis and turn axis (CameraRig.SteeringAxes): the steering right on the
        // rig's steering heading and up, turned with the picture's roll in the plane camera.
        public readonly List<Vector3D> Steering = new List<Vector3D>();
        public readonly List<Vector3D> SteerUps = new List<Vector3D>();
        // The rig's up each frame.
        public readonly List<Vector3D> Ups = new List<Vector3D>();
        // The picture as placed, with the rig's ViewUp (roll lag and bank share).
        public readonly List<MatrixD> Pictures = new List<MatrixD>();
        // The picture's angle behind its roll target (CameraRig.RollBehind), degrees.
        public readonly List<double> Behind = new List<double>();
        // The picture's roll from the rig's up (CameraRig.PictureRoll), degrees.
        public readonly List<double> Rolls = new List<double>();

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
            run.Rig.SteeringAxes(hull, out var steerRight, out var steerUp);
            run.Steering.Add(steerRight);
            run.SteerUps.Add(steerUp);
            run.Ups.Add(run.Rig.Up);
            run.Pictures.Add(MatrixD.CreateWorld(Vector3D.Zero, look, run.Rig.ViewUp));
            run.Behind.Add(run.Rig.RollBehind);
            run.Rolls.Add(run.Rig.PictureRoll);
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
    // (down/up). The tests allow PeakMargin above each, plus one degree a second. Before the split-S
    // roll followed an S-curve, a split-S changed spin by up to 22 in a
    // frame and spun sideways at up to 70 (98 rolled 165). Its half roll now takes
    // CameraRig.BigTurnSeconds on a flat-topped S-curve: up to 17, and 126 (rolled 165 lower).
    private const double PeakMargin = 0.1;

    internal static readonly Peak[] Peaks =
    {
        new Peak("loop", 120, -60f, 85f, 8.8, 0.0, 176),
        new Peak("loop", 120, -30f, 85f, 9.0, 0.0, 180),
        new Peak("loop", 120, -20f, 85f, 9.6, 0.0, 187),
        new Peak("loop", 120, -60f, 45f, 11.2, 0.0, 204),
        new Peak("loop", 120, -60f, 20f, 13.5, 0.0, 233),
        new Peak("loop", 120, -20f, 20f, 14.5, 0.0, 246),
        new Peak("loop banked 15", 120, -60f, 85f, 11.1, 37.7, 203),
        new Peak("loop banked 15", 120, -30f, 85f, 11.6, 37.7, 208),
        new Peak("loop banked 15", 120, -20f, 85f, 12.2, 37.6, 215),
        new Peak("loop banked 15", 120, -60f, 45f, 12.8, 31.3, 224),
        new Peak("loop banked 15", 120, -60f, 20f, 15.1, 24.9, 254),
        new Peak("loop banked 15", 120, -20f, 20f, 16.1, 25.1, 267),
        new Peak("dive", 120, -60f, 85f, 10.1, 0.0, 121),
        new Peak("dive", 120, -30f, 85f, 15.1, 0.0, 122),
        new Peak("dive", 120, -20f, 85f, 14.6, 0.0, 122),
        new Peak("dive", 120, -60f, 45f, 10.1, 0.0, 121),
        new Peak("dive", 120, -60f, 20f, 10.1, 0.0, 121),
        new Peak("dive", 120, -20f, 20f, 14.6, 0.0, 122),
        new Peak("dive banked 10", 120, -60f, 85f, 9.9, 13.7, 121),
        new Peak("dive banked 10", 120, -30f, 85f, 14.7, 14.1, 122),
        new Peak("dive banked 10", 120, -20f, 85f, 14.2, 16.9, 122),
        new Peak("dive banked 10", 120, -60f, 45f, 9.9, 13.7, 121),
        new Peak("dive banked 10", 120, -60f, 20f, 9.9, 13.7, 121),
        new Peak("dive banked 10", 120, -20f, 20f, 14.2, 16.9, 122),
        new Peak("split-S", 120, -60f, 85f, 8.7, 116.4, 177),
        new Peak("split-S", 120, -30f, 85f, 8.7, 124.6, 191),
        new Peak("split-S", 120, -20f, 85f, 9.0, 125.7, 199),
        new Peak("split-S", 120, -60f, 45f, 8.7, 116.4, 177),
        new Peak("split-S", 120, -60f, 20f, 8.7, 116.4, 177),
        new Peak("split-S", 120, -20f, 20f, 9.0, 125.7, 199),
        new Peak("split-S rolled 165", 120, -60f, 85f, 11.3, 97.8, 163),
        new Peak("split-S rolled 165", 120, -30f, 85f, 10.2, 109.6, 165),
        new Peak("split-S rolled 165", 120, -20f, 85f, 10.3, 112.1, 169),
        new Peak("split-S rolled 165", 120, -60f, 45f, 11.3, 97.8, 163),
        new Peak("split-S rolled 165", 120, -60f, 20f, 11.3, 97.8, 163),
        new Peak("split-S rolled 165", 120, -20f, 20f, 10.3, 112.1, 169),
        new Peak("loop", 180, -60f, 85f, 13.0, 0.0, 265),
        new Peak("loop", 180, -30f, 85f, 13.9, 0.0, 274),
        new Peak("loop", 180, -20f, 85f, 14.5, 0.0, 281),
        new Peak("loop", 180, -60f, 45f, 16.1, 0.0, 299),
        new Peak("loop", 180, -60f, 20f, 18.5, 0.0, 327),
        new Peak("loop", 180, -20f, 20f, 20.0, 0.0, 346),
        new Peak("loop banked 15", 180, -60f, 85f, 15.9, 48.6, 295),
        new Peak("loop banked 15", 180, -30f, 85f, 16.8, 48.6, 305),
        new Peak("loop banked 15", 180, -20f, 85f, 17.5, 48.6, 313),
        new Peak("loop banked 15", 180, -60f, 45f, 17.7, 40.2, 316),
        new Peak("loop banked 15", 180, -60f, 20f, 19.9, 28.4, 345),
        new Peak("loop banked 15", 180, -20f, 20f, 21.6, 30.5, 364),
        new Peak("dive", 180, -60f, 85f, 12.8, 0.0, 163),
        new Peak("dive", 180, -30f, 85f, 16.8, 0.0, 141),
        new Peak("dive", 180, -20f, 85f, 16.6, 0.0, 136),
        new Peak("dive", 180, -60f, 45f, 12.8, 0.0, 163),
        new Peak("dive", 180, -60f, 20f, 12.8, 0.0, 163),
        new Peak("dive", 180, -20f, 20f, 16.6, 0.0, 136),
        new Peak("dive banked 10", 180, -60f, 85f, 12.6, 17.9, 162),
        new Peak("dive banked 10", 180, -30f, 85f, 16.5, 17.3, 138),
        new Peak("dive banked 10", 180, -20f, 85f, 16.3, 20.9, 132),
        new Peak("dive banked 10", 180, -60f, 45f, 12.6, 17.9, 162),
        new Peak("dive banked 10", 180, -60f, 20f, 12.6, 17.9, 162),
        new Peak("dive banked 10", 180, -20f, 20f, 16.2, 20.9, 132),
        new Peak("split-S", 180, -60f, 85f, 10.5, 125.6, 166),
        new Peak("split-S", 180, -30f, 85f, 9.1, 126.2, 176),
        new Peak("split-S", 180, -20f, 85f, 9.5, 126.3, 182),
        new Peak("split-S", 180, -60f, 45f, 10.5, 125.6, 166),
        new Peak("split-S", 180, -60f, 20f, 10.5, 125.6, 166),
        new Peak("split-S", 180, -20f, 20f, 9.5, 126.3, 182),
        new Peak("split-S rolled 165", 180, -60f, 85f, 16.2, 105.8, 151),
        new Peak("split-S rolled 165", 180, -30f, 85f, 13.4, 113.0, 149),
        new Peak("split-S rolled 165", 180, -20f, 85f, 13.3, 115.6, 149),
        new Peak("split-S rolled 165", 180, -60f, 45f, 16.2, 105.8, 151),
        new Peak("split-S rolled 165", 180, -60f, 20f, 16.2, 105.8, 151),
        new Peak("split-S rolled 165", 180, -20f, 20f, 13.3, 115.6, 149),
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

    // After a split-S (clean or rolled 165) the camera turns no faster than ExitSpeedShare times the
    // plane does over the same 70 frames from the end of the loop view. Owner, 2026-12-13: speed over
    // swing; the split-S half roll in CameraRig.BigTurnSeconds reaches 1.65 (1.3 before).
    private const double ExitSpeedShare = 1.7;

    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void SplitSExitKeepsUpWithThePlane(Peak peak)
    {
        if (!peak.Name.StartsWith("split-S"))
            return;

        var run = Fly(Flight(peak.Name, peak.Pull), peak.Min, peak.Max);
        var exit = run.Exits[0];
        Assert.True(run.MostSpeed(exit, exit + 70) <= ExitSpeedShare * run.MostPlaneSpeed(exit, exit + 70),
            $"{run.MostSpeed(exit, exit + 70):F0} against {run.MostPlaneSpeed(exit, exit + 70):F0}");
    }
}
