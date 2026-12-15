using System;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: the Camera type setting and the plane's framing (CameraTypes). These pin the
// values kept in range, the switch's ease, and how the plane's framing defaults were chosen.
public class PlaneSettingsTests
{
    private const float Dt = 1f / 60f;

    [Theory]
    [InlineData(CameraType.Rover, CameraType.Rover)]
    [InlineData(CameraType.Plane, CameraType.Plane)]
    [InlineData((CameraType)2, CameraType.Rover)]
    [InlineData((CameraType)(-1), CameraType.Rover)]
    public void UnknownTypesAreTheRover(CameraType setting, CameraType expected) =>
        Assert.Equal(expected, CameraTypes.Known(setting));

    // A hand-edited config file can't take the plane's framing out of the sliders' range: 0% to 150%
    // and -45 to 15 degrees, as the rover's; NaN is the default. Look-up framing is always off.
    [Theory]
    [InlineData(25f, -7f, 25f, -7f)]
    [InlineData(-10f, -60f, 0f, -45f)]
    [InlineData(400f, 30f, 150f, 15f)]
    [InlineData(float.NaN, float.NaN, 25f, -7f)]
    [InlineData(0f, 0f, 0f, 0f)]
    public void PlaneFramingStaysInRange(float pivot, float chase, float expectedPivot, float expectedChase)
    {
        var framing = CameraTypes.PlaneFraming(pivot, chase);
        Assert.Equal(expectedPivot, framing.PivotLevel);
        Assert.Equal(expectedChase, framing.ChasePitch);
        Assert.Equal(0f, framing.LookUpFraming);
    }

    [Fact]
    public void TheDefaultsAre25PercentAndMinus7()
    {
        Assert.Equal(25f, CameraTypes.PlanePivotDefault);
        Assert.Equal(-7f, CameraTypes.PlaneChaseDefault);
    }

    // The rover's framing passes through untouched while the plane's share is 0, whatever its values,
    // so the rover camera frames exactly as before.
    [Theory]
    [InlineData(100f, -15f, 20f)]
    [InlineData(0f, -45f, 0f)]
    [InlineData(150f, 15f, 35f)]
    [InlineData(37.3f, -2.7f, 11.1f)]
    public void RoverFramingIsUntouched(float pivot, float chase, float framing)
    {
        var rover = new CameraTypes.Framing { PivotLevel = pivot, ChasePitch = chase, LookUpFraming = framing };
        var mixed = CameraTypes.Mix(rover, CameraTypes.PlaneFraming(25f, -7f), CameraTypes.StepShare(0f, false, Dt, false));
        Assert.Equal(rover.PivotLevel, mixed.PivotLevel);
        Assert.Equal(rover.ChasePitch, mixed.ChasePitch);
        Assert.Equal(rover.LookUpFraming, mixed.LookUpFraming);
    }

    // The switch eases the framing over one second on a smoothstep, either way; a new cockpit snaps.
    [Fact]
    public void TheSwitchEasesTheFramingOverOneSecond()
    {
        var rover = new CameraTypes.Framing { PivotLevel = 100f, ChasePitch = -15f, LookUpFraming = 20f };
        var plane = CameraTypes.PlaneFraming(25f, -7f);
        var share = 0f;
        var last = rover;
        for (var k = 1; k <= 60; k++)
        {
            share = CameraTypes.StepShare(share, true, Dt, false);
            var now = CameraTypes.Mix(rover, plane, share);
            // A smoothstep over a second moves at most 1.5 times the average speed a frame.
            Assert.InRange(last.PivotLevel - now.PivotLevel, 0f, 75f * 1.5f * Dt + 1e-3f);
            Assert.InRange(now.ChasePitch - last.ChasePitch, 0f, 8f * 1.5f * Dt + 1e-3f);
            last = now;
        }

        Assert.Equal(1f, share, 4);
        Assert.Equal(plane.PivotLevel, CameraTypes.Mix(rover, plane, CameraTypes.StepShare(share, true, Dt, false)).PivotLevel);
        Assert.Equal(0f, CameraTypes.StepShare(1f, false, Dt, true));
        Assert.Equal(1f, CameraTypes.StepShare(0f, true, Dt, true));
        Assert.Equal(1f - Dt, CameraTypes.StepShare(1f, false, Dt, false), 5);
        Assert.Equal(0f, CameraTypes.StepShare(float.NaN, false, Dt, false));
    }

    // How the defaults were chosen. A plane flies level in the plane camera; the camera is placed as
    // ShipCamera.Place places it (no lag, nothing in the way) at its distance, the zoom times the
    // plane's size. The plane's flight line, straight ahead of the nose, must show at least
    // ClearDeg above the top of the hull's box at its tail, the nearest top point: for a tall plane
    // (roof 0.35 of its size above the centre of mass, tail 0.8 of its size behind) at the starting
    // zoom 3x, and for a typical fighter (0.2 and 0.75) at the closest default zoom 1.5x. Of the
    // slider steps, 25% and -7 degrees are the lowest pivot with the flattest angle that pass: a
    // pivot at the centre of mass needs -9, the middle of the upper hull (50%) -5. The plane sits
    // 1 to 2 degrees below the middle of the screen.
    private const double ClearDeg = 2.0;

    private static readonly (string Name, double Roof, double Tail, float Zoom)[] Shapes =
    {
        ("tall plane, starting zoom", 0.35, 0.8, 3f),
        ("fighter, closest zoom", 0.2, 0.75, 1.5f),
        ("fighter, starting zoom", 0.2, 0.75, 3f),
    };

    private static (double Clear, double Below) Frame(float pivot, float chase, double roof, double tail, float zoom)
    {
        const double size = 10.0;
        var rig = new CameraRig();
        var hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Up);
        for (var k = 0; k < 120; k++)
        {
            rig.Step(new CameraRig.Input
            {
                Hull = hull,
                OnPlanet = true,
                GravityUp = Vector3D.Up,
                Chasing = true,
                Settings = new CameraRig.Settings { PitchMin = -60f, PitchMax = 85f, ChasePitch = chase, ReturnToCenter = true, Plane = true },
                Fresh = k == 0,
                Take = k == 0,
            }, Dt);
        }

        var com = Vector3D.Zero;
        var top = roof * size;
        var pivotPoint = CameraMath.Pivot(com, rig.PivotUp, Vector3D.Dot(com, rig.PivotUp) + top, pivot / 100f);
        var camera = pivotPoint - CameraMath.Direction(rig.Heading, rig.Up, rig.ArmPitch) * size * zoom;
        var look = CameraMath.Direction(rig.Heading, rig.Up, rig.Pitch);
        var tailTop = com + hull.Up * top + hull.Backward * tail * size;
        var toTail = tailTop - camera;
        var clear = -MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(toTail, hull.Up), Vector3D.Dot(toTail, hull.Forward)));
        var toCom = com - camera;
        var viewUp = Vector3D.Normalize(rig.Up - look * Vector3D.Dot(rig.Up, look));
        var below = -MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(toCom, viewUp), Vector3D.Dot(toCom, look)));
        return (clear, below);
    }

    private static bool Clears(float pivot, float chase) =>
        Shapes.All(s => s.Name.StartsWith("fighter, starting") || Frame(pivot, chase, s.Roof, s.Tail, s.Zoom).Clear >= ClearDeg);

    [Fact]
    public void TheDefaultsKeepTheFlightLineClearOfTheHull()
    {
        foreach (var shape in Shapes)
        {
            var (clear, below) = Frame(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault, shape.Roof, shape.Tail, shape.Zoom);
            Assert.True(clear >= ClearDeg, $"{shape.Name}: {clear:F1}");
            Assert.InRange(below, 0.0, 2.5);
        }
    }

    [Fact]
    public void TheDefaultsAreTheLowestAndFlattestThatClear()
    {
        Assert.True(Clears(25f, -7f));
        Assert.False(Clears(25f, -6f));
        Assert.False(Clears(20f, -7f));
        Assert.True(Clears(0f, -9f));
        Assert.False(Clears(0f, -8f));
        Assert.True(Clears(50f, -5f));
        Assert.False(Clears(50f, -4f));
    }
}
