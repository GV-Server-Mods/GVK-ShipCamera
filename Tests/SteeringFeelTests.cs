using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: "I keep wanting the plane to fly by the motion of the mouse on the screen, not
// with the direction of the plane's up". In the plane camera the mouse steers by the picture: its
// axes are the plane's wings and up turned about the nose by the picture's roll (bank share and roll
// lag, CameraRig.SteeringAxes), so a pull-up moves the nose straight up the screen and a mouse turn
// straight sideways at every setting. At bank share 100% and roll lag 0 that is the plane's own axes.
public class SteeringFeelTests
{
    private const float Dt = 1f / 60f;

    // The most a mouse pull-up or turn leans off straight up or straight sideways on screen, degrees.
    // The axes turn about the nose and the picture about the look line, about 8 degrees off it, so
    // they part by a fraction of a degree in a steep picture roll (0.37 at most, 2026-12-14).
    private const double MostLean = 0.5;

    // The most roll a pure mouse pitch or turn asks of the gyros, in the mouse's own units (a full
    // turn is CameraMath.FullTorqueInput): rounding only (below 1e-6, 2026-12-14).
    private const float MostRollLeak = 1e-5f;

    private readonly ITestOutputHelper output;

    public SteeringFeelTests(ITestOutputHelper output) => this.output = output;

    private static readonly float[] Lags = { 0f, 0.2f, 0.6f };
    private static readonly float[] Shares = { 100f, 75f, 50f, 0f };
    private static readonly double[] Banks = { 20.0, 40.0, 60.0, 75.0 };

    // The signed angle in degrees from a to b about axis, both seen across it.
    private static double Angle(Vector3D a, Vector3D b, Vector3D axis)
    {
        a -= axis * Vector3D.Dot(a, axis);
        b -= axis * Vector3D.Dot(b, axis);
        return MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(Vector3D.Cross(a, b), axis), Vector3D.Dot(a, b)));
    }

    // How a small turn of the plane about axis moves its nose on the screen, in the picture's own
    // axes: (sideways, up), positive right and up.
    private static (double Side, double Up) OnScreen(MatrixD picture, MatrixD hull, Vector3D axis)
    {
        var motion = Vector3D.Cross(axis, hull.Forward);
        return (Vector3D.Dot(motion, picture.Right), Vector3D.Dot(motion, picture.Up));
    }

    // The angle in degrees a motion leans off straight up the screen (or straight down, for a push),
    // positive to the right.
    private static double OffUp((double Side, double Up) m) => MathHelper.ToDegrees(Math.Atan2(m.Side * Math.Sign(m.Up), Math.Abs(m.Up)));

    // The angle a motion leans off straight sideways, positive up.
    private static double OffSide((double Side, double Up) m) => MathHelper.ToDegrees(Math.Atan2(m.Up * Math.Sign(m.Side), Math.Abs(m.Side)));

    // The mouse's input as CameraRelativeSteer gives it to the gyros, and the turn it makes in the
    // world: MyShipController torques by -rotation about Right and Up, -roll about Backward.
    private static Vector3D Steer(TransitionTests.Run run, int k, Vector2 mouse, out Vector2 rotation, out float roll)
    {
        var hull = run.Hulls[k];
        CameraMath.CameraRelativeSteer(mouse, run.Steering[k], run.SteerUps[k], hull.Right, hull.Up, hull.Backward, out rotation, out roll);
        return -(hull.Right * rotation.X + hull.Up * rotation.Y + hull.Backward * roll * CameraMath.RollPerTurn);
    }

    private static (Vector3D Pitch, Vector3D Yaw) MouseAxes(TransitionTests.Run run, int k) =>
        (Steer(run, k, new Vector2(10f, 0f), out _, out _), Steer(run, k, new Vector2(0f, 10f), out _, out _));

    // A level turn at a steady bank, turning 15 degrees a second about gravity's up (toward the low
    // wing), for three seconds.
    private static IEnumerable<MatrixD> BankedTurn(double bank)
    {
        var banked = MatrixD.CreateRotationZ(MathHelper.ToRadians(bank));
        var way = -Math.Sign(banked.Right.Y);
        for (var i = 0; i < 180; i++)
            yield return banked * MatrixD.CreateRotationY(MathHelper.ToRadians(way * 15.0 * i * Dt));
    }

    // Where a pull-up sends the nose in the world: the share of its motion that climbs (toward the
    // sky), and the share that turns it sideways along the horizon.
    private static (double Climb, double Turn) InTheWorld(MatrixD hull, Vector3D axis)
    {
        var motion = Vector3D.Normalize(Vector3D.Cross(axis, hull.Forward));
        return (motion.Y, Math.Sqrt(Math.Max(0.0, 1.0 - motion.Y * motion.Y)));
    }

    // ---- In a banked turn ----

    // A pull-up goes straight up the screen and a mouse turn straight sideways, at every bank, bank
    // share and roll lag. What the nose does in the world follows the picture: at bank share 100% a
    // pull-up tightens the turn (it climbs by the cosine of the bank), at 0% (the picture level below
    // 45 degrees of bank) it climbs toward the sky.
    [Fact]
    public void APullUpGoesUpTheScreenInABankedTurn()
    {
        output.WriteLine("bank  share  lag  | picture vs plane | pull-up on screen: up, side (deg off up) | mouse turn: side, up (deg off side) | pull-up in the world: climb, turn");
        foreach (var bank in Banks)
        {
            foreach (var share in Shares)
            {
                foreach (var lag in Lags)
                {
                    var run = RollTests.Fly(BankedTurn(bank), lag, share);
                    var k = run.Pictures.Count - 1;
                    var (pitchAxis, yawAxis) = MouseAxes(run, k);
                    var pull = OnScreen(run.Pictures[k], run.Hulls[k], pitchAxis);
                    var turn = OnScreen(run.Pictures[k], run.Hulls[k], yawAxis);
                    var off = Angle(run.Views[k].Up, run.Pictures[k].Up, run.Pictures[k].Forward);
                    // A pull-up: the mouse that moves the nose up the screen.
                    var world = InTheWorld(run.Hulls[k], pitchAxis * Math.Sign(pull.Up));
                    output.WriteLine($"{bank,4:F0}  {share,5:F0}  {lag,3:F1}  | {off,8:F1}         | {pull.Up,6:F2} {pull.Side,6:F2} ({OffUp(pull),6:F2})               | {turn.Side,6:F2} {turn.Up,6:F2} ({OffSide(turn),6:F2})           | {world.Climb,5:F2} {world.Turn,5:F2}");

                    Assert.InRange(Math.Abs(OffUp(pull)), 0.0, MostLean);
                    Assert.InRange(Math.Abs(OffSide(turn)), 0.0, MostLean);
                    // Pitch and yaw are the same size: the game treats them alike.
                    var pullSize = Math.Sqrt(pull.Side * pull.Side + pull.Up * pull.Up);
                    var turnSize = Math.Sqrt(turn.Side * turn.Side + turn.Up * turn.Up);
                    Assert.InRange(pullSize / turnSize, 0.98, 1.02);

                    var planeBank = Math.Abs(Angle(Vector3D.Up, run.Views[k].Up, run.Views[k].Forward));
                    if (share == 100f && lag == 0f)
                        Assert.InRange(Math.Abs(OffUp(pull)), 0.0, 1e-6);
                    // The nose climbs by the cosine of the picture's bank: a level picture climbs.
                    var pictureBank = Math.Abs(Angle(Vector3D.Up, run.Pictures[k].Up, run.Pictures[k].Forward));
                    Assert.InRange(world.Climb, Math.Cos(MathHelper.ToRadians(pictureBank)) - 0.03, Math.Cos(MathHelper.ToRadians(pictureBank)) + 0.03);
                    if (share == 0f && planeBank <= CameraRig.BankFadeStartDeg)
                        Assert.True(world.Climb > 0.98, $"bank {bank} lag {lag}: climbs {world.Climb:F3}");
                }
            }
        }
    }

    // In space there is no bank share: the axes are as they were, but for roll lag, which trails the
    // camera's own slow turn about the look line in a steady turn (the camera looks a little down on
    // the plane while it yaws) by under a degree, and the axes trail with it. A pull-up goes up the
    // screen.
    [Fact]
    public void InSpaceTheAxesAreThePlanes()
    {
        foreach (var lag in Lags)
        {
            foreach (var share in Shares)
            {
                var run = RollTests.Fly(BankedTurn(60.0), lag, share, (frame, input) =>
                {
                    input.OnPlanet = false;
                    return input;
                });
                for (var k = 0; k < run.Hulls.Count; k++)
                {
                    var hull = run.Hulls[k];
                    Assert.InRange(Math.Abs(run.Rolls[k]), 0.0, lag == 0f ? 0.0 : 1.0);
                    Assert.True(Vector3D.Distance(run.Steering[k], RollTests.Turn(hull.Right, hull.Forward, run.Rolls[k])) < 1e-6, $"frame {k}");
                    Assert.True(Vector3D.Distance(run.SteerUps[k], RollTests.Turn(run.Ups[k], hull.Forward, run.Rolls[k])) < 1e-6, $"frame {k}");
                }

                var last = run.Pictures.Count - 1;
                var pull = OnScreen(run.Pictures[last], run.Hulls[last], MouseAxes(run, last).Pitch);
                Assert.InRange(Math.Abs(OffUp(pull)), 0.0, lag == 0f ? 1e-6 : MostLean);
            }
        }
    }

    // ---- No roll ----

    // A pure mouse pitch or turn, of any size, asks for no roll in any flight at any setting, and the
    // gyros get the same amount of turn as the plane's own axes would give (the torque cap holds).
    [Theory]
    [MemberData(nameof(RollTests.Names), MemberType = typeof(RollTests))]
    public void TheMouseNeverRolls(string name)
    {
        var mice = new[] { new Vector2(3f, 0f), new Vector2(0f, -5f), new Vector2(40f, 0f), new Vector2(0f, 25f), new Vector2(12f, 9f), new Vector2(-40f, 25f) };
        var most = 0f;
        foreach (var lag in Lags)
        {
            foreach (var share in Shares)
            {
                var run = RollTests.Fly(RollTests.Flight(name), lag, share);
                for (var k = 0; k < run.Hulls.Count; k++)
                {
                    foreach (var mouse in mice)
                    {
                        Steer(run, k, mouse, out var rotation, out var roll);
                        most = Math.Max(most, Math.Abs(roll));
                        var vanilla = mouse.Length() > CameraMath.FullTorqueInput ? mouse * (CameraMath.FullTorqueInput / mouse.Length()) : mouse;
                        Assert.True(Math.Abs(rotation.Length() - vanilla.Length()) < 1e-3f, $"lag {lag} share {share} frame {k}, mouse {mouse}: {rotation}");
                    }
                }
            }
        }

        output.WriteLine($"{name}: most roll {most:E2}");
        Assert.InRange(most, 0f, MostRollLeak);
    }

    // ---- Fades ----

    // The flights where bank share fades out (near straight up or down, and upside down): the axes
    // turn with the picture. They follow the plane's own turn, not the camera's smoother one, so they
    // can change up to 4 degrees a second in a frame more than the plane or the picture (3.7 at most,
    // a split-S at bank share 75%, 2026-12-14), and at bank share 50% or more never more than the
    // plane plus 15, the picture's own limit (RollTests.NoFlightJerksThePicture).
    [Theory]
    [InlineData("knife edge")]
    [InlineData("knife edge slow")]
    [InlineData("climb 90")]
    [InlineData("dive 120")]
    [InlineData("dive 180")]
    [InlineData("dive 85 rolled")]
    [InlineData("loop 120")]
    [InlineData("loop 180")]
    [InlineData("loop banked 15")]
    [InlineData("split-S 120")]
    [InlineData("split-S rolled 165")]
    [InlineData("split-S at 180")]
    [InlineData("inverted")]
    public void TheAxesFadeWithThePicture(string name)
    {
        foreach (var lag in Lags)
        {
            foreach (var share in Shares)
            {
                var run = RollTests.Fly(RollTests.Flight(name), lag, share);
                var axes = MostAxesChange(run);
                var picture = MostChange(run.Pictures);
                output.WriteLine($"{name} lag {lag} share {share}: axes {axes:F1}, picture {picture:F1}, plane {run.PlaneChange():F1}, most picture roll {run.Rolls.Max(Math.Abs):F1}");
                Assert.True(axes <= Math.Max(picture, run.PlaneChange()) + 4.0, $"lag {lag} share {share}: axes {axes:F1} against the picture's {picture:F1}");
                if (share >= 50f)
                    Assert.True(axes <= run.PlaneChange() + 15.0, $"lag {lag} share {share}: axes {axes:F1} against the plane's {run.PlaneChange():F1}");
            }
        }
    }

    // The mouse's axes as a frame: right, up and the nose between them.
    private static MatrixD Axes(TransitionTests.Run run, int k) =>
        MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Cross(run.SteerUps[k], run.Steering[k]), run.SteerUps[k]);

    private static double MostAxesChange(TransitionTests.Run run) =>
        MostChange(Enumerable.Range(0, run.Hulls.Count).Select(k => Axes(run, k)).ToList());

    // The largest change in a frame's spin in one frame, degrees a second.
    private static double MostChange(IReadOnlyList<MatrixD> frames)
    {
        var most = 0.0;
        for (var k = 2; k < frames.Count; k++)
            most = Math.Max(most, (TransitionTests.Spin(frames[k - 1], frames[k]) - TransitionTests.Spin(frames[k - 2], frames[k - 1])).Length());
        return most;
    }

    // ---- Roll lag ----

    // Rolling into a 60 degree bank at 90 degrees a second: roll lag leaves the picture behind the
    // plane, and the axes with it, so a pull-up stays up the screen through the roll. What that costs:
    // the axes trail the plane's wings by up to the lag's angle, and keep turning after the plane stops
    // rolling until the picture catches up.
    [Fact]
    public void RollingInTheAxesTrailWithThePicture()
    {
        output.WriteLine("share  lag  | most lean on screen | most axes behind the wings | axes still turning after the roll: most, after 0.5 s (deg/s)");
        foreach (var share in Shares)
        {
            foreach (var lag in Lags)
            {
                var run = RollTests.Fly(Flights.Segments(0.0, (0.0, 90.0, 60.0 / 90.0), (15.0, 0.0, 3.0)), lag, share);
                var lean = 0.0;
                var behind = 0.0;
                for (var k = 1; k < run.Pictures.Count; k++)
                {
                    lean = Math.Max(lean, Math.Abs(OffUp(OnScreen(run.Pictures[k], run.Hulls[k], MouseAxes(run, k).Pitch))));
                    behind = Math.Max(behind, Math.Abs(run.Rolls[k] - run.Rolls[0]));
                }

                // The roll ends at frame 40; how fast the axes still turn against the wings after.
                const int end = 40;
                var after = 0.0;
                for (var k = end + 1; k < run.Rolls.Count; k++)
                    after = Math.Max(after, Math.Abs(run.Rolls[k] - run.Rolls[k - 1]) / Dt);
                var late = Math.Abs(run.Rolls[end + 31] - run.Rolls[end + 30]) / Dt;
                output.WriteLine($"{share,5:F0}  {lag,3:F1}  | {lean,6:F2}              | {behind,6:F1}                     | {after,6:F1} {late,6:F1}");

                Assert.InRange(lean, 0.0, MostLean);
                if (share == 100f && lag == 0f)
                    Assert.Equal(0.0, behind);
            }
        }
    }

    // A switch of Camera type in a banked turn: the steering axes ease from the level camera's to the
    // plane camera's with the view (CameraRig.Turn); afterwards they are the picture's.
    [Fact]
    public void AfterASwitchToPlaneTheAxesAreThePictures()
    {
        var run = RollTests.Fly(BankedTurn(60.0), 0.2f, 75f, (frame, input) =>
        {
            input.Settings.Plane = frame >= 60;
            return input;
        });
        var most = 0.0;
        for (var k = 60; k < run.Hulls.Count; k++)
        {
            var hull = run.Hulls[k];
            var off = Vector3D.Distance(run.Steering[k], RollTests.Turn(hull.Right, hull.Forward, run.Rolls[k]));
            most = Math.Max(most, off);
            if (k >= 60 + 120)
                Assert.True(off < 1e-6, $"frame {k}: {off:F4}");
        }

        // The axes start to turn with the switch, a step of 15.6 degrees a second in a frame as before
        // the picture's roll joined them (2026-12-14): the roll adds none.
        var before = MostChange(Enumerable.Range(0, run.Hulls.Count).Select(k =>
        {
            var hull = run.Hulls[k];
            var up = RollTests.Turn(run.SteerUps[k], hull.Forward, -run.Rolls[k]);
            return MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Cross(up, RollTests.Turn(run.Steering[k], hull.Forward, -run.Rolls[k])), up);
        }).ToList());
        Assert.True(MostAxesChange(run) <= before + 0.1, $"{MostAxesChange(run):F1} against {before:F1} without the picture's roll");
        output.WriteLine($"most the steering axis was off the picture's during the switch: {MathHelper.ToDegrees(2 * Math.Asin(Math.Min(1.0, most / 2))):F1} degrees");
    }
}
