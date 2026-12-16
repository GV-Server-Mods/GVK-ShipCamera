using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: holding Alt and looking up or down in the plane camera with roll lag made the
// picture tilt off the camera and swing back, sickening (CameraRig.Roll). The lag trailed the look's
// own turn about the look line: up to 29 degrees at lag 0.2 and 44 at lag 0.6, turning the look at
// 60 to 85 degrees up with the plane still. These fly the plane camera with free look (pitch limits
// -89 and 89) and read the picture as ShipCamera places it. Spins are degrees a second about the
// view; a "change" is the largest change of that spin in one frame.
public class FreeLookRollTests
{
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper output;

    public FreeLookRollTests(ITestOutputHelper output) => this.output = output;

    private sealed class Run
    {
        public readonly List<MatrixD> Pictures = new List<MatrixD>();
        public readonly List<double> Behind = new List<double>();
        public readonly List<double> Rolls = new List<double>();
        public readonly List<Vector3D> SteerRights = new List<Vector3D>();
        public readonly List<Vector3D> SteerUps = new List<Vector3D>();
    }

    // look(frame): the free look's step this frame (X pitch, Y yaw, degrees), or null with Alt let go.
    private static Run Fly(IEnumerable<MatrixD> flight, float lag, float share, Func<int, Vector2?> look)
    {
        var rig = new CameraRig();
        var framing = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);
        var run = new Run();
        var frame = 0;
        foreach (var hull in flight)
        {
            var step = look(frame);
            rig.Step(new CameraRig.Input
            {
                Hull = hull, OnPlanet = true, GravityUp = Vector3D.Up, Chasing = true,
                FreeLook = step.HasValue, Look = step ?? Vector2.Zero,
                Settings = new CameraRig.Settings
                {
                    PitchMin = -89f, PitchMax = 89f, ChasePitch = framing.ChasePitch, ReturnToCenter = true,
                    Framing = framing.LookUpFraming, Plane = true, RollLag = lag, CalmBank = CameraTypes.CalmBank(share),
                },
                Fresh = frame == 0, Take = frame == 0,
            }, Dt);
            run.Pictures.Add(MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(rig.Heading, rig.Up, rig.Pitch), rig.ViewUp));
            run.Behind.Add(rig.RollBehind);
            run.Rolls.Add(rig.PictureRoll);
            rig.SteeringAxes(hull, out var right, out var up);
            run.SteerRights.Add(right);
            run.SteerUps.Add(up);
            frame++;
        }

        return run;
    }

    // Free look moves only, Alt held from frame 60 to 300 and let go after (the look returns to the
    // nose): up and down to the limits, or up (or down) by pitch then turned at 180 degrees a second.
    private static Func<int, Vector2?> Look(string kind)
    {
        Vector2 move = kind switch
        {
            "up and down" => Vector2.Zero,
            "turned at 60 up" => new Vector2(60f / 60f, 0f),
            "turned at 85 up" => new Vector2(85f / 60f, 0f),
            "turned at 85 down" => new Vector2(-85f / 60f, 0f),
            _ => throw new ArgumentException(kind),
        };
        if (kind == "up and down")
            return k => k < 60 ? null : k < 120 ? new Vector2(1.5f, 0f) : k < 240 ? new Vector2(-1.5f, 0f) : k < 300 ? new Vector2(1.5f, 0f) : (Vector2?)null;
        return k => k < 60 ? null : k < 120 ? move : k < 240 ? new Vector2(0f, 3f) : k < 300 ? Vector2.Zero : (Vector2?)null;
    }

    public static IEnumerable<object[]> StillCases() =>
        from bank in new[] { 0.0, 40.0 }
        from lag in new[] { 0.2f, 0.6f }
        from share in new[] { 0f, 50f, 100f }
        from kind in new[] { "up and down", "turned at 60 up", "turned at 85 up", "turned at 85 down" }
        select new object[] { bank, lag, share, kind };

    // With the plane holding still, level or banked 40, moving the free look (and letting go of Alt)
    // never rolls the picture off the camera, and the picture and the mouse's steering axes are those
    // at roll lag 0.
    [Theory]
    [MemberData(nameof(StillCases))]
    public void FreeLookAloneNeverRollsThePicture(double bank, float lag, float share, string kind)
    {
        IEnumerable<MatrixD> Still() => Enumerable.Repeat(MatrixD.CreateRotationZ(MathHelper.ToRadians(bank)), 420);
        var run = Fly(Still(), lag, share, Look(kind));
        var none = Fly(Still(), 0f, share, Look(kind));
        for (var k = 0; k < run.Pictures.Count; k++)
        {
            Assert.True(Math.Abs(run.Behind[k]) < 1e-6, $"frame {k}: {run.Behind[k]:F3} degrees behind");
            Assert.True(Math.Abs(run.Rolls[k] - none.Rolls[k]) < 1e-6, $"frame {k}: picture roll {run.Rolls[k]:F3} against {none.Rolls[k]:F3} ({run.Rolls[k] - none.Rolls[k]:E1}, behind {run.Behind[k]:E1})");
            Assert.True((run.Pictures[k].Up - none.Pictures[k].Up).Length() < 1e-9, $"frame {k}: picture up off lag 0");
            Assert.True((run.SteerRights[k] - none.SteerRights[k]).Length() < 1e-9, $"frame {k}: steering right off lag 0");
            Assert.True((run.SteerUps[k] - none.SteerUps[k]).Length() < 1e-9, $"frame {k}: steering up off lag 0");
        }
    }

    // Review of main, 2026-12-15: after free look stops and returns to the nose, the bank share's aim
    // trail lets out all it held, so the picture settles on the calm part of the bank (offset =
    // calm * level) and stays there: the last second's picture roll holds still.
    [Theory]
    [InlineData(0.0, 50f)]
    [InlineData(40.0, 50f)]
    [InlineData(40.0, 0f)]
    public void FreeLookSettlesTheBankShareAfterItStops(double bank, float share)
    {
        var rig = new CameraRig();
        var framing = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);
        var look = Look("turned at 85 up");
        var rolls = new List<double>();
        var hull = MatrixD.CreateRotationZ(MathHelper.ToRadians(bank));
        for (var frame = 0; frame < 600; frame++)
        {
            var step = look(frame);
            rig.Step(new CameraRig.Input
            {
                Hull = hull, OnPlanet = true, GravityUp = Vector3D.Up, Chasing = true,
                FreeLook = step.HasValue, Look = step ?? Vector2.Zero,
                Settings = new CameraRig.Settings
                {
                    PitchMin = -89f, PitchMax = 89f, ChasePitch = framing.ChasePitch, ReturnToCenter = true,
                    Framing = framing.LookUpFraming, Plane = true, CalmBank = CameraTypes.CalmBank(share),
                },
                Fresh = frame == 0, Take = frame == 0,
            }, Dt);
            rolls.Add(rig.PictureRoll);
        }

        Assert.True(Math.Abs(rig.AimTrailBehind) < 1e-6, $"aim trail {rig.AimTrailBehind:E2} at the end");
        var last = rolls.Skip(540).ToList();
        Assert.True(last.Max() - last.Min() < 1e-6, $"picture roll still moving: {last.Min():F4} to {last.Max():F4}");
        output.WriteLine($"settled picture roll {last.Last():F3}");
    }

    // The look set over the first second (from the default chase), then held while the plane rolls
    // at 90 degrees a second for 4 seconds, at a bank share (100, the default, follows the whole bank).
    private static Run Rolling(float look, float lag, float share = 100f) =>
        Fly(Flights.Segments(0.0, (0.0, 0.0, 2.0), (0.0, 90.0, 4.0), (0.0, 0.0, 3.0)), lag, share,
            k => k < 10 ? null : k < 70 ? new Vector2((look - CameraTypes.PlaneChaseDefault) / 60f, 0f) : Vector2.Zero);

    private static (double Spin, double Change) ScreenSpin(Run run)
    {
        double most = 0.0, change = 0.0, last = double.NaN;
        for (var k = 80; k < run.Pictures.Count; k++)
        {
            var spin = Vector3D.Dot(TransitionTests.Spin(run.Pictures[k - 1], run.Pictures[k]), run.Pictures[k].Forward);
            most = Math.Max(most, Math.Abs(spin));
            if (!double.IsNaN(last))
                change = Math.Max(change, Math.Abs(spin - last));
            last = spin;
        }

        return (most, change);
    }

    public static IEnumerable<object[]> RollingCases() =>
        from look in new[] { 60f, 85f, -60f, -85f }
        from lag in new[] { 0.2f, 0.6f }
        from share in new[] { 100f, 50f, 0f }
        select new object[] { look, lag, share };

    // A 90 degree a second roll with the look held 60 or 85 degrees up or down: the picture spins
    // about the view no faster than at roll lag 0 (45 degrees a second at 60, 11 at 85), and the lag
    // smooths that spin by as much as it does looking along the nose (to about half its change at
    // lag 0.2 and a quarter at 0.6). Before, a look moved there during the roll left the picture
    // spinning 18 to 19 degrees a second at 85. At bank share 50 and 0 the spin stays under roll
    // lag 0's at that share (review of PR #10, finding 11), and the lag takes at least a quarter off
    // its change: at 85 the roll carries the look through the steep-look fade, which already eases
    // the change at lag 0 (25 degrees a second in a frame at share 0, 39 before 2026-12-15) and leaves
    // the lag less to smooth.
    [Theory]
    [MemberData(nameof(RollingCases))]
    public void RollingPlaneWithTheLookHeldStaysGentle(float look, float lag, float share)
    {
        var lagged = ScreenSpin(Rolling(look, lag, share));
        var still = ScreenSpin(Rolling(look, 0f, share));
        var nose = ScreenSpin(Rolling(CameraTypes.PlaneChaseDefault, lag, share)).Change / ScreenSpin(Rolling(CameraTypes.PlaneChaseDefault, 0f, share)).Change;
        output.WriteLine($"spin {lagged.Spin:F1} against {still.Spin:F1}; change {lagged.Change:F2} against {still.Change:F2}, {lagged.Change / still.Change:F2} of lag 0's, {nose:F2} along the nose");
        Assert.True(lagged.Spin <= still.Spin + 0.1, $"{lagged.Spin:F1} against {still.Spin:F1} at lag 0");
        if (share == 100f)
            Assert.True(lagged.Spin <= (Math.Abs(look) > 70f ? 11.0 : 45.5), $"{lagged.Spin:F1}");
        var most = share == 100f ? nose + 0.02 : Math.Max(nose + 0.02, 0.8);
        Assert.True(lagged.Change / still.Change <= most, $"{lagged.Change / still.Change:F2} of lag 0's change, {nose:F2} along the nose");
    }

    public static IEnumerable<object[]> SweepCases() =>
        from lag in new[] { 0.2f, 0.6f }
        from share in new[] { 100f, 50f, 0f }
        select new object[] { lag, share };

    // Free look swept up, down and side to side while the plane rolls at 90 degrees a second (review
    // of PR #10, finding 11). The look's own motion spins the picture at roll lag 0 too (120 degrees a
    // second here at bank share 100). The lag catches up what it carried as the look leaves the nose,
    // which adds at most a third of the plane's roll to that spin (21 at lag 0.2, 27 at 0.6), and it
    // never makes the spin change faster in a frame than at roll lag 0.
    [Theory]
    [MemberData(nameof(SweepCases))]
    public void SweepingFreeLookWhileRollingStaysUnderThePlanesRoll(float lag, float share)
    {
        Func<int, Vector2?> sweep = k => k < 60 ? null : new Vector2((float)(2.5 * Math.Sin(k / 30.0)), (float)(2.0 * Math.Cos(k / 45.0)));
        Run Roll(float l) => Fly(Flights.Segments(0.0, (0.0, 0.0, 1.0), (0.0, 90.0, 5.0), (0.0, 0.0, 2.0)), l, share, sweep);
        var lagged = ScreenSpin(Roll(lag));
        var still = ScreenSpin(Roll(0f));
        output.WriteLine($"spin {lagged.Spin:F1} (lag 0 {still.Spin:F1}), change {lagged.Change:F2} (lag 0 {still.Change:F2})");
        Assert.True(lagged.Spin <= still.Spin + 30.0, $"{lagged.Spin:F1} against {still.Spin:F1} at lag 0");
        Assert.True(lagged.Change <= still.Change + 0.1, $"{lagged.Change:F2} against {still.Change:F2} at lag 0");
    }

    public static IEnumerable<object[]> SmoothSweepCases() =>
        from lag in new[] { 0f, 0.2f }
        from share in new[] { 100f, 50f, 0f }
        select new object[] { lag, share };

    // The same sweep, through steep looks up and down while the plane rolls: the picture's spin never
    // changes by more than 10 degrees a second in a frame at bank share 100 (8 at roll lag 0, the
    // look's own motion), 22.5 at 50 and 35 at 0 (17 and 27 at roll lag 0). Owner, 2026-12-15: before,
    // the bank share's offset faded in and out with the look's steepness at once, and the spin
    // changed by up to 51 degrees a second in a frame at share 50 and 97 at share 0, with roll lag 0
    // or 0.2 (CameraRig.OffsetLookLag).
    [Theory]
    [MemberData(nameof(SmoothSweepCases))]
    public void SweepingFreeLookWhileRollingKeepsTheSpinSmooth(float lag, float share)
    {
        Func<int, Vector2?> sweep = k => k < 60 ? null : new Vector2((float)(2.5 * Math.Sin(k / 30.0)), (float)(2.0 * Math.Cos(k / 45.0)));
        var run = ScreenSpin(Fly(Flights.Segments(0.0, (0.0, 0.0, 1.0), (0.0, 90.0, 5.0), (0.0, 0.0, 2.0)), lag, share, sweep));
        var most = 10.0 + 25.0 * (1.0 - share / 100.0);
        output.WriteLine($"spin {run.Spin:F1}, change {run.Change:F1} in a frame");
        Assert.True(run.Change <= most, $"spin changed by {run.Change:F1} degrees a second in a frame, over {most:F1}");
    }
}
