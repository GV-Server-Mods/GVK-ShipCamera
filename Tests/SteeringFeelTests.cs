using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14, after flying roll lag and bank share: a mouse pull-up in a banked turn seemed to
// yaw the plane into the turn. These measure what the mouse does in the plane camera and how it
// looks on screen. The mouse steers in the plane's own axes at every roll lag and bank share; bank
// share below 100% rolls only the picture, so on screen a pull-up (about the plane's wings) moves
// the nose up and sideways, toward the inside of the turn, by the angle between the picture's up and
// the plane's up.
public class SteeringFeelTests
{
    private const float Dt = 1f / 60f;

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

    // The mouse's pull-up and its turn, as CameraRelativeSteer gives them to the gyros: the turn's
    // axes in the world, from the steering right and the rig's up.
    private static (Vector3D Pitch, Vector3D Yaw) MouseAxes(TransitionTests.Run run, int k)
    {
        var hull = run.Hulls[k];
        CameraMath.CameraRelativeSteer(new Vector2(10f, 0f), run.Steering[k], run.Ups[k], hull.Right, hull.Up, hull.Backward, out var pitch, out var pitchRoll);
        CameraMath.CameraRelativeSteer(new Vector2(0f, 10f), run.Steering[k], run.Ups[k], hull.Right, hull.Up, hull.Backward, out var yaw, out var yawRoll);
        // MyShipController torques by -rotation about Right and Up, -roll about Backward.
        Vector3D Turn(Vector2 rotation, float roll) => -(hull.Right * rotation.X + hull.Up * rotation.Y + hull.Backward * roll * CameraMath.RollPerTurn);
        return (Turn(pitch, pitchRoll), Turn(yaw, yawRoll));
    }

    // A level turn at a steady bank, turning 15 degrees a second about gravity's up (toward the low
    // wing), for three seconds.
    private static IEnumerable<MatrixD> BankedTurn(double bank)
    {
        var banked = MatrixD.CreateRotationZ(MathHelper.ToRadians(bank));
        var way = -Math.Sign(banked.Right.Y);
        for (var i = 0; i < 180; i++)
            yield return banked * MatrixD.CreateRotationY(MathHelper.ToRadians(way * 15.0 * i * Dt));
    }

    [Fact]
    public void WhatAPullUpLooksLikeInABankedTurn()
    {
        output.WriteLine("bank  share  lag  | picture vs plane up | pull-up on screen: up, side (deg off up) | mouse turn: side, up (deg off sideways) | sizes");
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
                    var pullOff = OffUp(pull);
                    var turnOff = OffSide(turn);
                    var pullSize = Math.Sqrt(pull.Side * pull.Side + pull.Up * pull.Up);
                    var turnSize = Math.Sqrt(turn.Side * turn.Side + turn.Up * turn.Up);
                    output.WriteLine($"{bank,4:F0}  {share,5:F0}  {lag,3:F1}  | {off,8:F1}            | {pull.Up,6:F2} {pull.Side,6:F2} ({pullOff,6:F1})               | {turn.Side,6:F2} {turn.Up,6:F2} ({turnOff,6:F1})               | {pullSize:F2} {turnSize:F2}");

                    // Steady: the pull-up's tilt on screen is the picture's tilt against the plane,
                    // the part of the bank the picture leaves out, and roll lag adds nothing.
                    Assert.InRange(Math.Abs(Math.Abs(pullOff) - Math.Abs(off)), 0.0, 0.5);
                    Assert.InRange(Math.Abs(Math.Abs(turnOff) - Math.Abs(off)), 0.0, 0.5);
                    // Pitch and yaw are the same size: the game treats them alike.
                    Assert.InRange(pullSize / turnSize, 0.98, 1.02);
                }
            }
        }
    }

    // Bank share 100% and roll lag 0: a pull-up goes straight up the screen in any bank, a mouse turn
    // straight sideways, as before roll lag and bank share. Below 45 degrees of bank, the tilt is the
    // part of the bank the picture leaves out: (100% - share) * bank, toward the inside of the turn.
    [Theory]
    [InlineData(20.0)]
    [InlineData(40.0)]
    [InlineData(60.0)]
    [InlineData(75.0)]
    public void APullUpTiltsByTheBankLeftOut(double bank)
    {
        foreach (var share in Shares)
        {
            var run = RollTests.Fly(BankedTurn(bank), 0f, share);
            var k = run.Pictures.Count - 1;
            var (pitchAxis, _) = MouseAxes(run, k);
            var pull = OnScreen(run.Pictures[k], run.Hulls[k], pitchAxis);
            var tilt = OffUp(pull);
            var planeBank = Angle(Vector3D.Up, run.Views[k].Up, run.Views[k].Forward);
            if (share == 100f)
                Assert.InRange(Math.Abs(tilt), 0.0, 1e-6);
            if (Math.Abs(planeBank) <= CameraRig.BankFadeStartDeg)
                Assert.InRange(Math.Abs(tilt), Math.Abs(planeBank) * (1.0 - share / 100.0) - 0.05, Math.Abs(planeBank) * (1.0 - share / 100.0) + 0.05);

            // Toward the inside of the turn: the side the plane's up leans to on screen.
            if (share < 100f)
                Assert.Equal(Math.Sign(Vector3D.Dot(run.Views[k].Up, run.Pictures[k].Right)), Math.Sign(pull.Side * Math.Sign(pull.Up)));
        }
    }

    // In space the mouse steers in the plane's axes too, at every setting, and the picture is the
    // plane's: a pull-up goes straight up the screen. Roll lag trails the picture's own slow turn
    // about the look line in a steady turn (the camera looks a little down on the plane while it
    // yaws), by under a degree.
    [Fact]
    public void InSpaceAPullUpGoesStraightUp()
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
                    Assert.True(Vector3D.Distance(run.Steering[k], run.Hulls[k].Right) < 1e-6, $"frame {k}");
                var last = run.Pictures.Count - 1;
                var pull = OnScreen(run.Pictures[last], run.Hulls[last], MouseAxes(run, last).Pitch);
                Assert.InRange(Math.Abs(OffUp(pull)), 0.0, lag == 0f ? 1e-6 : 1.0);
            }
        }
    }

    // Rolling into the bank: roll lag leaves the picture behind the plane for a moment, so a pull-up
    // made during or just after the roll tilts further on screen; it settles to the steady tilt.
    [Fact]
    public void RollingInTiltsAPullUpForAMoment()
    {
        output.WriteLine("share  lag  | most tilt while rolling to 60 at 90 a second | steady tilt");
        foreach (var share in Shares)
        {
            foreach (var lag in Lags)
            {
                var run = RollTests.Fly(Flights.Segments(0.0, (0.0, 90.0, 60.0 / 90.0), (15.0, 0.0, 3.0)), lag, share);
                var most = 0.0;
                for (var k = 1; k < run.Pictures.Count; k++)
                {
                    most = Math.Max(most, Math.Abs(OffUp(OnScreen(run.Pictures[k], run.Hulls[k], MouseAxes(run, k).Pitch))));
                }

                var last = run.Pictures.Count - 1;
                var end = OnScreen(run.Pictures[last], run.Hulls[last], MouseAxes(run, last).Pitch);
                output.WriteLine($"{share,5:F0}  {lag,3:F1}  | {most,6:F1} | {Math.Abs(OffUp(end)),6:F1}");
            }
        }
    }

    // A switch of Camera type in a banked turn: the steering axes ease from the level camera's to the
    // plane's with the view (CameraRig.Turn); afterwards they are the plane's.
    [Fact]
    public void AfterASwitchToPlaneTheAxesAreThePlanes()
    {
        var run = RollTests.Fly(BankedTurn(60.0), 0.2f, 75f, (frame, input) =>
        {
            input.Settings.Plane = frame >= 60;
            return input;
        });
        var most = 0.0;
        for (var k = 60; k < run.Hulls.Count; k++)
        {
            var off = Vector3D.Distance(run.Steering[k], run.Hulls[k].Right);
            most = Math.Max(most, off);
            if (k >= 60 + 120)
                Assert.True(off < 1e-6, $"frame {k}: {off:F4}");
        }

        output.WriteLine($"most the steering axis was off the wings during the switch: {MathHelper.ToDegrees(2 * Math.Asin(Math.Min(1.0, most / 2))):F1} degrees");
    }
}
