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

    [Theory]
    [InlineData(-45f)]
    [InlineData(-10f)]
    [InlineData(0f)]
    public void OrbitFollowsViewLevelOrDown(float pitch) =>
        Assert.Equal(pitch, CameraMath.OrbitPitch(pitch, 12f));

    [Theory]
    [InlineData(12f)]
    [InlineData(30f)]
    [InlineData(85f)]
    public void OrbitHoldsPastTheBlend(float pitch) =>
        Assert.Equal(6f, CameraMath.OrbitPitch(pitch, 12f), 5);

    [Fact]
    public void OrbitStartsAtTheViewPitchAndSlowsToAStop()
    {
        Assert.Equal(4.5f, CameraMath.OrbitPitch(6f, 12f), 5);
        Assert.Equal(0.1f, CameraMath.OrbitPitch(0.1f, 12f), 2);
    }

    [Theory]
    [InlineData(5f)]
    [InlineData(85f)]
    public void NoBlendMeansNoDip(float pitch) => Assert.Equal(0f, CameraMath.OrbitPitch(pitch, 0f));

    private static double CameraHeight(float pitch, float blend)
    {
        var orbit = CameraMath.Direction(Forward, Up, CameraMath.OrbitPitch(pitch, blend));
        return (new Vector3D(0, 10, 0) - orbit * 30.0).Y;
    }

    // Owner, 2026-12-06: with a large blend the camera climbed back up while looking up.
    [Theory]
    [InlineData(0f)]
    [InlineData(12f)]
    [InlineData(30f)]
    [InlineData(45f)]
    public void LookingUpNeverRaisesTheCamera(float blend)
    {
        var previous = CameraHeight(0f, blend);
        for (var p = 0.1f; p <= 85f; p += 0.1f)
        {
            var height = CameraHeight(p, blend);
            Assert.True(height <= previous + 1e-9, $"camera rose at pitch {p} with blend {blend}");
            Assert.True(previous - height < 0.1, $"camera jumped at pitch {p} with blend {blend}");
            previous = height;
        }
    }

    [Theory]
    [InlineData(12f)]
    [InlineData(30f)]
    [InlineData(45f)]
    public void HeightIsContinuousAtTheBlendEnd(float blend)
    {
        Assert.Equal(CameraHeight(blend, blend), CameraHeight(blend - 0.01f, blend), 3);
        Assert.Equal(CameraHeight(blend, blend), CameraHeight(blend + 0.01f, blend), 9);
        Assert.Equal(CameraHeight(blend, blend), CameraHeight(85f, blend), 9);
    }

    [Fact]
    public void NoBlendHoldsAtPivotHeight()
    {
        for (var p = 0f; p <= 85f; p += 1f)
            Assert.Equal(10.0, CameraHeight(p, 0f), 6);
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

    [Fact]
    public void PivotSitsAboveTheTopByTheMargin()
    {
        var pivot = CameraMath.Pivot(new Vector3D(4, 1, 7), Up, 3.0, 1.5f);
        Assert.Equal(new Vector3D(4, 4.5, 7), pivot);
    }

    [Fact]
    public void PivotNeverDropsBelowTheCentreOfMass()
    {
        var pivot = CameraMath.Pivot(new Vector3D(0, 5, 0), Up, 2.0, 1.5f);
        Assert.Equal(6.5, pivot.Y, 6);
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
