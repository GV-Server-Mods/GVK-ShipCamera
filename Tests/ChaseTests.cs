using System;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the camera's yaw lagged a turn like vanilla's. The chase (free look on Alt, Alt
// released) runs once a game frame at 60 fps, as ShipCamera.Aim does.
public class ChaseTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3D Up = Vector3D.Up;

    // Degrees the camera's heading trails a vehicle turning steadily at turnDeg a second, once settled.
    private static double SteadyLag(double turnDeg, Func<Vector3D, Vector3D, Vector3D> chase)
    {
        var hull = Vector3D.Forward;
        var heading = hull;
        for (var frame = 0; frame < 600; frame++)
        {
            hull = CameraMath.Yaw(hull, Up, (float)(turnDeg * Dt));
            heading = chase(heading, hull);
        }

        return Math.Abs(CameraMath.YawBetween(heading, hull, Up));
    }

    private static Vector3D OldChase(Vector3D heading, Vector3D target) =>
        CameraMath.Flatten(Vector3D.Lerp(heading, target, CameraMath.Follow(Dt, 1f / 6f)), Up, heading);

    private static Vector3D NewChase(Vector3D heading, Vector3D target) =>
        CameraMath.ChaseHeading(heading, target, Up, Dt);

    // A rover across a slope rolled rollDeg, its nose bobbing bumpDeg each way bumpHz times a second.
    // Returns the swing, peak to peak, of the heading it chases and of the camera's heading, in degrees.
    private static void BumpYaw(double rollDeg, double bumpDeg, double bumpHz, Func<Vector3D, Vector3D, Vector3D> chase,
        out double hullSwing, out double cameraSwing)
    {
        var heading = Vector3D.Forward;
        double hullMin = 0, hullMax = 0, camMin = 0, camMax = 0;
        for (var frame = 0; frame < 600; frame++)
        {
            var bump = bumpDeg * Math.Sin(2.0 * Math.PI * bumpHz * frame * Dt);
            var hull = MatrixD.CreateRotationX(MathHelper.ToRadians(bump)) * MatrixD.CreateRotationZ(MathHelper.ToRadians(rollDeg));
            var target = CameraMath.Flatten(hull.Forward, Up, heading);
            heading = chase(heading, target);
            if (frame < 300)
                continue;
            var hullYaw = CameraMath.YawBetween(Vector3D.Forward, target, Up);
            var camYaw = CameraMath.YawBetween(Vector3D.Forward, heading, Up);
            hullMin = Math.Min(hullMin, hullYaw);
            hullMax = Math.Max(hullMax, hullYaw);
            camMin = Math.Min(camMin, camYaw);
            camMax = Math.Max(camMax, camYaw);
        }

        hullSwing = hullMax - hullMin;
        cameraSwing = camMax - camMin;
    }

    // Behind a steady turn the camera trails by 4.8, 14.4 and 29.8 degrees at the old rate of 6,
    // and by 2.8, 8.3 and 16.8 at 10.
    [Theory]
    [InlineData(30.0, 4.8, 2.8)]
    [InlineData(90.0, 14.4, 8.3)]
    [InlineData(180.0, 29.8, 16.8)]
    public void YawTrailsATurnLess(double turnDeg, double oldLag, double newLag)
    {
        Assert.Equal(oldLag, SteadyLag(turnDeg, OldChase), 1);
        Assert.Equal(newLag, SteadyLag(turnDeg, NewChase), 1);
    }

    // Owner, 2026-12-13: pitch lag the same as yaw's.
    [Fact]
    public void PitchChasesAtTheYawRate() => Assert.Equal(CameraMath.YawChaseRate, CameraMath.PitchChaseRate);

    // On level ground a bump only pitches the rover, so the heading it chases never moves.
    [Fact]
    public void BumpsOnLevelGroundDontTurnTheCamera()
    {
        BumpYaw(0.0, 10.0, 2.0, NewChase, out var hullSwing, out var cameraSwing);
        Assert.True(hullSwing < 1e-3 && cameraSwing < 1e-3);
    }

    // Across a 20 degree slope, a nose bobbing 10 degrees each way swings the level heading 6.9
    // degrees peak to peak. The faster yaw passes more of it (2 bumps a second: 3.0 degrees at 6,
    // 4.3 at 10), still well under the vehicle's own swing.
    [Theory]
    [InlineData(1.0, 5.9)]
    [InlineData(2.0, 4.3)]
    [InlineData(4.0, 2.6)]
    public void BumpsAcrossASlopeShakeTheYawLessThanTheVehicle(double bumpHz, double most)
    {
        BumpYaw(20.0, 10.0, bumpHz, NewChase, out var hullSwing, out var cameraSwing);
        Assert.True(cameraSwing <= most, $"camera {cameraSwing:F2}");
        Assert.True(cameraSwing < hullSwing);
    }
}
