using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

public class CameraMathTests
{
    private const double Eps = 1e-6;
    private static readonly Vector3D Up = Vector3D.Up;
    private static readonly Vector3D Forward = Vector3D.Forward;

    [Theory]
    [InlineData(-70f, -60f)]
    [InlineData(-60f, -60f)]
    [InlineData(10f, 10f)]
    [InlineData(85f, 85f)]
    [InlineData(90f, 85f)]
    public void PitchClampsToLimits(float pitch, float expected) =>
        Assert.Equal(expected, CameraMath.ClampPitch(pitch, -60f, 85f));

    private const float Air = 90f;

    [Theory]
    [InlineData(-45f)]
    [InlineData(0f)]
    [InlineData(40f)]
    [InlineData(70f)]
    public void InOpenAirTheArmFollowsTheView(float pitch) =>
        Assert.Equal(pitch, CameraMath.OrbitPitch(pitch, Air, 12f));

    [Theory]
    [InlineData(20f)]
    [InlineData(30f)]
    [InlineData(85f)]
    public void ArmHoldsAtTheFloorPastTheBlend(float pitch) =>
        Assert.Equal(8f, CameraMath.OrbitPitch(pitch, 8f, 12f), 5);

    [Fact]
    public void NoBlendStopsHardAtTheFloor()
    {
        Assert.Equal(5f, CameraMath.OrbitPitch(5f, 8f, 0f));
        Assert.Equal(8f, CameraMath.OrbitPitch(8.1f, 8f, 0f));
        Assert.Equal(8f, CameraMath.OrbitPitch(85f, 8f, 0f));
    }

    [Fact]
    public void FloorPitchMeetsTheFloor()
    {
        Assert.Equal(30f, CameraMath.FloorPitch(15.0, 30.0), 4);
        Assert.Equal(-30f, CameraMath.FloorPitch(-15.0, 30.0), 4);
        Assert.Equal(90f, CameraMath.FloorPitch(500.0, 30.0), 4);
    }

    // Pivot heightAboveFloor metres above the ground floor, camera 30 m out.
    private static double CameraHeight(float pitch, double heightAboveFloor, float blend, float framing = 0f)
    {
        var floorPitch = CameraMath.FloorPitch(heightAboveFloor, 30.0);
        var arm = CameraMath.OrbitPitch(CameraMath.FramedPitch(pitch, framing, blend), floorPitch, blend);
        var orbit = CameraMath.Direction(Forward, Up, arm);
        return heightAboveFloor - orbit.Y * 30.0;
    }

    [Theory]
    [InlineData(-30f, -30f)]
    [InlineData(0f, 0f)]
    [InlineData(20f, 10f)]
    [InlineData(40f, 20f)]
    [InlineData(85f, 65f)]
    public void FramingTrailsTheViewWhenLookingUp(float pitch, float expected) =>
        Assert.Equal(expected, CameraMath.FramedPitch(pitch, 20f, 0f), 4);

    [Fact]
    public void NoFramingFollowsTheView() => Assert.Equal(60f, CameraMath.FramedPitch(60f, 0f, 12f));

    // Owner, 2026-12-06: framing was harsh even at the largest blend. The camera's swing now keeps
    // the looking-down rate through level view and, with a blend, never stops while looking up.
    [Theory]
    [InlineData(0f, 0.24f)]
    [InlineData(12f, 0.5f)]
    [InlineData(30f, 0.69f)]
    public void FramingEasesInWithTheBlend(float blend, float minRate)
    {
        const float step = 0.01f;
        var rateAtLevel = (CameraMath.FramedPitch(step, 20f, blend) - CameraMath.FramedPitch(0f, 20f, blend)) / step;
        Assert.True(rateAtLevel > 0.99f, $"kink at level view: rate {rateAtLevel}");

        for (var p = 0f; p <= 85f; p += step)
        {
            var rate = (CameraMath.FramedPitch(p + step, 20f, blend) - CameraMath.FramedPitch(p, 20f, blend)) / step;
            Assert.True(rate >= minRate, $"swing slowed to {rate} at pitch {p}");
        }
    }

    // Owner, 2026-12-06: high in the air, looking up showed the grid's belly in mid-screen.
    [Theory]
    [InlineData(12f, 500.0, 20f)]
    [InlineData(12f, 4.0, 20f)]
    [InlineData(0f, 500.0, 35f)]
    [InlineData(30f, 0.0, 10f)]
    public void FramingKeepsTheCameraDroppingSmoothly(float blend, double heightAboveFloor, float framing)
    {
        var previous = CameraHeight(-60f, heightAboveFloor, blend, framing);
        for (var p = -59.9f; p <= 85f; p += 0.1f)
        {
            var height = CameraHeight(p, heightAboveFloor, blend, framing);
            Assert.True(height <= previous + 1e-9, $"camera rose at pitch {p}");
            Assert.True(previous - height < 0.1, $"camera jumped at pitch {p}");
            Assert.True(height >= -1e-4, $"camera below the floor at pitch {p}");
            previous = height;
        }
    }

    // Owner, 2026-12-06: at the ground floor the camera climbed back up while looking up further.
    [Theory]
    [InlineData(0f, 0.0)]
    [InlineData(12f, 0.0)]
    [InlineData(12f, 4.0)]
    [InlineData(12f, 100.0)]
    [InlineData(30f, 4.0)]
    [InlineData(45f, -3.0)]
    public void LookingUpNeverRaisesTheCameraOrSinksItBelowTheFloor(float blend, double heightAboveFloor)
    {
        var previous = CameraHeight(-60f, heightAboveFloor, blend);
        for (var p = -59.9f; p <= 85f; p += 0.1f)
        {
            var height = CameraHeight(p, heightAboveFloor, blend);
            Assert.True(height <= previous + 1e-9, $"camera rose at pitch {p}");
            Assert.True(previous - height < 0.1, $"camera jumped at pitch {p}");
            Assert.True(height >= -1e-4, $"camera below the floor at pitch {p}");
            previous = height;
        }
    }

    // Owner, 2026-12-06: high in the air the camera keeps dropping as the view tilts up.
    [Fact]
    public void InOpenAirTheCameraKeepsDropping() =>
        Assert.True(CameraHeight(60f, 500.0, 12f) < CameraHeight(30f, 500.0, 12f) - 10.0);

    [Theory]
    [InlineData(12f)]
    [InlineData(30f)]
    public void ArmIsContinuousWhereTheBlendStarts(float blend) =>
        Assert.Equal(CameraMath.OrbitPitch(20f - blend - 0.01f, 20f, blend), CameraMath.OrbitPitch(20f - blend + 0.01f, 20f, blend), 1);

    private static readonly Vector2 Mouse = new Vector2(2f, 3f);

    private static void Steer(Vector3D right, Vector3D up, Vector3D backward, out Vector2 rotation, out float roll) =>
        CameraMath.CameraRelativeSteer(Mouse, Vector3D.Right, Up, right, up, backward, out rotation, out roll);

    [Fact]
    public void LevelHullSteersAsVanilla()
    {
        Steer(Vector3D.Right, Vector3D.Up, Vector3D.Backward, out var rotation, out var roll);
        Assert.Equal(Mouse, rotation);
        Assert.Equal(0f, roll);
    }

    // Owner, 2026-12-06: upside down the mouse steered inverted.
    [Fact]
    public void UpsideDownHullInvertsBothAxes()
    {
        Steer(Vector3D.Left, Vector3D.Down, Vector3D.Backward, out var rotation, out var roll);
        Assert.Equal(-Mouse, rotation);
        Assert.Equal(0f, roll);
    }

    [Fact]
    public void HullOnItsSideSwapsYawAndPitch()
    {
        Steer(Vector3D.Down, Vector3D.Right, Vector3D.Backward, out var rotation, out _);
        Assert.Equal(new Vector2(-3f, 2f), rotation);
    }

    // Nose straight up: turning about gravity's up is a roll for the hull, at the gyro scale.
    [Fact]
    public void NoseUpHullYawsWithRoll()
    {
        Steer(Vector3D.Right, Vector3D.Backward, Vector3D.Down, out var rotation, out var roll);
        Assert.Equal(new Vector2(2f, 0f), rotation);
        Assert.Equal(-0.75f, roll, 5);
    }

    [Fact]
    public void TopOfAnUprightBox() =>
        Assert.Equal(2.0, CameraMath.TopAlong(Up, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward, new Vector3(1, 2, 3)), 6);

    [Fact]
    public void TopOfABoxOnItsSide()
    {
        // Rotated 90 degrees about X: the box's backward axis now points up.
        var m = MatrixD.CreateRotationX(MathHelper.PiOver2);
        var top = CameraMath.TopAlong(Up, new Vector3D(0, 5, 0), m.Right, m.Up, m.Backward, new Vector3(1, 2, 3));
        Assert.Equal(8.0, top, 4);
    }

    // Owner, 2026-12-06: pivot height as a proportion of the grid, 0 = centre of mass, 1 = top.
    [Theory]
    [InlineData(0f, 1.0)]
    [InlineData(0.5f, 2.0)]
    [InlineData(1f, 3.0)]
    [InlineData(1.5f, 4.0)]
    public void PivotLevelScalesFromCentreOfMassToTop(float level, double expectedY) =>
        Assert.Equal(new Vector3D(4, expectedY, 7), CameraMath.Pivot(new Vector3D(4, 1, 7), Up, 3.0, level));

    [Fact]
    public void PivotNeverDropsBelowTheCentreOfMass()
    {
        var pivot = CameraMath.Pivot(new Vector3D(0, 5, 0), Up, 2.0, 1f);
        Assert.Equal(5.0, pivot.Y, 6);
    }

    [Fact]
    public void FloorRaisesALowCamera()
    {
        var center = new Vector3D(0, -1000, 0);
        var raised = CameraMath.RaiseAboveGround(new Vector3D(0, 1, 0), center, 1000, 2.5f);
        Assert.Equal(2.5, raised.Y, 6);
        Assert.Equal(0.0, raised.X, 6);
    }

    [Fact]
    public void FloorKeepsAHighCamera()
    {
        var position = new Vector3D(3, 40, -2);
        Assert.Equal(position, CameraMath.RaiseAboveGround(position, new Vector3D(0, -1000, 0), 1000, 2.5f));
    }

    [Fact]
    public void FloorRaisesAlongThePlanetRadius()
    {
        var position = new Vector3D(600, 790, 0);
        var raised = CameraMath.RaiseAboveGround(position, Vector3D.Zero, 1000, 3f);
        Assert.Equal(1003.0, raised.Length(), 6);
        Assert.Equal(0.0, Vector3D.Distance(Vector3D.Normalize(position), Vector3D.Normalize(raised)), 6);
    }

    [Fact]
    public void FlattenDropsTheUpComponent()
    {
        var flat = CameraMath.Flatten(new Vector3D(0, 5, -1), Up, Vector3D.Right);
        Assert.True(Vector3D.Distance(Forward, flat) < Eps);
    }

    [Fact]
    public void FlattenFallsBackWhenStraightUp()
    {
        var flat = CameraMath.Flatten(Up, Up, Vector3D.Left);
        Assert.True(Vector3D.Distance(Vector3D.Left, flat) < Eps);
    }

    [Fact]
    public void PositiveYawTurnsLeft()
    {
        var turned = CameraMath.Yaw(Forward, Up, 90f);
        Assert.True(Vector3D.Distance(Vector3D.Left, turned) < Eps);
    }

    // Owner, 2026-12-06: in space up is the ship's up, turned to gravity's up as gravity rises.
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.05f, 0f)]
    [InlineData(0.15f, 0.5f)]
    [InlineData(0.25f, 1f)]
    [InlineData(1f, 1f)]
    public void GravityWeightBlendsBetweenSpaceAndPlanet(float gravityG, float expected) =>
        Assert.Equal(expected, CameraMath.GravityWeight(gravityG, 0.05f, 0.25f), 4);

    [Fact]
    public void TurnTowardGoesPartWay()
    {
        var half = CameraMath.TurnToward(Vector3D.Right, Up, 0.5f);
        Assert.True(Vector3D.Distance(Vector3D.Normalize(Vector3D.Right + Up), half) < Eps);
        Assert.True(Vector3D.Distance(Up, CameraMath.TurnToward(Vector3D.Right, Up, 1f)) < Eps);
    }

    // An upside-down ship at the gravity edge: the blend must not pass through a zero vector.
    [Fact]
    public void TurnTowardHandlesOppositeVectors()
    {
        var half = CameraMath.TurnToward(Vector3D.Down, Up, 0.5f);
        Assert.Equal(1.0, half.Length(), 6);
        Assert.Equal(0.0, Vector3D.Dot(half, Up), 6);
        Assert.True(Vector3D.Distance(Up, CameraMath.TurnToward(Vector3D.Down, Up, 1f)) < 1e-5);
    }

    [Fact]
    public void HeadingTurnsWithUp()
    {
        // The ship pitches nose up 90 degrees in space: the level heading (forward) turns to the old up.
        var carried = CameraMath.CarryWithUp(Forward, Up, Vector3D.Backward);
        Assert.True(Vector3D.Distance(Up, carried) < Eps);
        Assert.Equal(Forward, CameraMath.CarryWithUp(Forward, Up, Up));
    }

    // Owner, 2026-12-06: World of Warships style ellipse orbit shaped by the grid.
    [Fact]
    public void EllipseIsFarBehindAndCloseAtTheSides()
    {
        Assert.Equal(50.0, CameraMath.EllipseRadius(Forward, Forward, Vector3D.Right, 50.0, 10.0, 1f), 6);
        Assert.Equal(10.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 1f), 6);
        var diagonal = CameraMath.EllipseRadius(Vector3D.Normalize(Forward + Vector3D.Right), Forward, Vector3D.Right, 50.0, 10.0, 1f);
        Assert.InRange(diagonal, 10.0, 50.0);
    }

    [Fact]
    public void EllipseShapeZeroIsACircle()
    {
        Assert.Equal(50.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 0f), 6);
        Assert.Equal(30.0, CameraMath.EllipseRadius(Vector3D.Right, Forward, Vector3D.Right, 50.0, 10.0, 0.5f), 6);
    }

    [Fact]
    public void HalfSpanOfABoxTurnedSideways()
    {
        // A 10 x 2 x 40 box yawed 90 degrees: its 40 m length now lies along world X.
        var span = CameraMath.HalfSpanAlong(Vector3D.Right, Vector3D.Forward, Vector3D.Up, Vector3D.Right, new Vector3(5, 1, 20));
        Assert.Equal(20.0, span, 6);
    }

    // Return to center off keeps this angle and re-applies it with Yaw as the hull turns.
    [Theory]
    [InlineData(0f)]
    [InlineData(35f)]
    [InlineData(-120f)]
    [InlineData(179f)]
    public void YawBetweenUndoesYaw(float yaw) =>
        Assert.Equal(yaw, CameraMath.YawBetween(Forward, CameraMath.Yaw(Forward, Up, yaw), Up), 3);

    [Fact]
    public void DirectionAndPitchRoundTrip()
    {
        for (var p = -60f; p <= 85f; p += 5f)
            Assert.Equal(p, CameraMath.PitchOf(CameraMath.Direction(Forward, Up, p), Up), 3);
    }

    [Fact]
    public void ScrollUpZoomsInByOneStep() =>
        Assert.Equal(3f / CameraMath.ZoomStepPerNotch, CameraMath.Zoom(3f, CameraMath.WheelNotch, 1.5f, 8f), 5);

    [Fact]
    public void ScrollDownZoomsOutByOneStep() =>
        Assert.Equal(3f * CameraMath.ZoomStepPerNotch, CameraMath.Zoom(3f, -CameraMath.WheelNotch, 1.5f, 8f), 5);

    [Theory]
    [InlineData(1.6f, 10, 1.5f)]
    [InlineData(7.9f, -10, 8f)]
    public void ZoomStaysInRange(float zoom, int notches, float expected) =>
        Assert.Equal(expected, CameraMath.Zoom(zoom, notches * CameraMath.WheelNotch, 1.5f, 8f), 5);

    [Fact]
    public void NoLagSnaps() => Assert.Equal(1f, CameraMath.Follow(1f / 60f, 0f));

    [Fact]
    public void LagClosesPartOfTheGap()
    {
        var follow = CameraMath.Follow(1f / 60f, 0.12f);
        Assert.InRange(follow, 0.1f, 0.15f);
    }
}
