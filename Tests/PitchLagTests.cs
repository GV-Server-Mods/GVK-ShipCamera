using System;
using System.Collections.Generic;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: on the ship's up (the loop view, and space) the camera's pitch trails the plane's
// pull the way the level camera's does, by the pull's rate over CameraMath.PitchChaseRate, and the
// roll stays the ship's.
public class PitchLagTests
{
    private const float Dt = 1f / 60f;
    private const float Chase = -15f;

    // Wings level, heading north, then pitchRate (degrees a second, nose up) and rollRate applied
    // about the plane's own axes each frame.
    private static IEnumerable<MatrixD> Pull(double seconds, double pitchRate, double rollRate = 0.0, float dt = Dt)
    {
        var hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Up);
        for (var k = 0; k * dt < seconds; k++)
        {
            yield return hull;
            var turn = MatrixD.CreateFromAxisAngle(hull.Right, MathHelper.ToRadians(pitchRate * dt))
                * MatrixD.CreateFromAxisAngle(hull.Forward, MathHelper.ToRadians(rollRate * dt));
            hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.TransformNormal(hull.Forward, turn), Vector3D.TransformNormal(hull.Up, turn));
        }
    }

    // In space (the ship's up), one pitch per frame.
    private static List<float> Fly(IEnumerable<MatrixD> flight, float min = -60f, float max = 85f, bool freeLook = false, float dt = Dt)
    {
        var rig = new CameraRig();
        var settings = new CameraRig.Settings { PitchMin = min, PitchMax = max, ChasePitch = Chase, ReturnToCenter = true };
        var pitches = new List<float>();
        var first = true;
        foreach (var hull in flight)
        {
            rig.Step(new CameraRig.Input
            {
                Hull = hull,
                Chasing = true,
                FreeLook = freeLook && !first,
                Settings = settings,
                Fresh = first,
                Take = first,
            }, dt);
            pitches.Add(rig.Pitch);
            first = false;
        }

        return pitches;
    }

    private static float Last(List<float> pitches) => pitches[pitches.Count - 1];

    [Theory]
    [InlineData(30.0, 5.0)]
    [InlineData(90.0, 15.0)]
    [InlineData(180.0, 30.0)]
    public void SteadyPullLagsByRateOverChaseRate(double rate, double lag)
    {
        Assert.Equal(Chase - lag, Last(Fly(Pull(4.0, rate))), 2);
    }

    // The same in the loop view on a planet: frames on the ship camera alone, a third of a second
    // after the turn into it, sit pull / PitchChaseRate below the chase pitch.
    [Theory]
    [InlineData(90.0)]
    [InlineData(120.0)]
    public void LoopViewLagsByRateOverChaseRate(double pull)
    {
        var rig = new CameraRig();
        var settings = new CameraRig.Settings { PitchMin = -60f, PitchMax = 85f, ChasePitch = Chase, ReturnToCenter = true };
        var held = 0;
        var checkedFrames = 0;
        var k = 0;
        foreach (var hull in Flights.Loop(pull))
        {
            rig.Step(new CameraRig.Input
            {
                Hull = hull,
                OnPlanet = true,
                GravityUp = Vector3D.Up,
                Chasing = true,
                Settings = settings,
                Fresh = k == 0,
                Take = k == 0,
            }, Dt);
            held = rig.ShipShare >= 1f ? held + 1 : 0;
            if (held > 20)
            {
                Assert.Equal(Chase - pull / CameraMath.PitchChaseRate, rig.Pitch, 0);
                checkedFrames++;
            }

            k++;
        }

        Assert.True(checkedFrames > 0);
    }

    [Fact]
    public void CatchesUpWhenThePullStops()
    {
        var flight = new List<MatrixD>(Pull(2.0, 90.0));
        var last = flight[flight.Count - 1];
        for (var k = 0; k < 120; k++)
            flight.Add(last);
        var pitches = Fly(flight);
        Assert.True(pitches[119] < Chase - 14f);
        Assert.Equal(Chase, Last(pitches), 2);
    }

    [Fact]
    public void StoppedPlaneHasNoLag()
    {
        Assert.All(Fly(Pull(2.0, 0.0)), pitch => Assert.Equal(Chase, pitch, 4));
    }

    [Fact]
    public void RollLeavesPitchAlone()
    {
        var hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Up);
        var rolled = hull * MatrixD.CreateFromAxisAngle(hull.Forward, MathHelper.ToRadians(10.0));
        var yawed = hull * MatrixD.CreateFromAxisAngle(hull.Up, MathHelper.ToRadians(10.0));
        Assert.Equal(0f, CameraMath.NosePitchStep(hull, rolled), 4);
        Assert.Equal(0f, CameraMath.NosePitchStep(hull, yawed), 4);
        Assert.All(Fly(Pull(2.0, 0.0, 180.0)), pitch => Assert.Equal(Chase, pitch, 3));
    }

    [Fact]
    public void NosePitchStepIsSignedNoseUp()
    {
        var hull = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Forward, Vector3D.Up);
        var up = MatrixD.CreateWorld(Vector3D.Zero, CameraMath.Direction(Vector3D.Forward, Vector3D.Up, 5f), CameraMath.Direction(Vector3D.Forward, Vector3D.Up, 95f));
        Assert.Equal(5f, CameraMath.NosePitchStep(hull, up), 3);
        Assert.Equal(-5f, CameraMath.NosePitchStep(up, hull), 3);
    }

    // The lag slows into the look-down limit and never passes it.
    [Theory]
    [InlineData(-20f)]
    [InlineData(-30f)]
    public void LagStaysInsideTheLookLimit(float min)
    {
        var pitches = Fly(Pull(4.0, 180.0), min);
        Assert.All(pitches, pitch => Assert.True(pitch >= min - 1e-3f, $"{pitch} below {min}"));
        Assert.True(Last(pitches) < Chase - 1f);
    }

    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 120f)]
    [InlineData(1f / 144f)]
    public void LagIsTheSameAtAnyFrameRate(float dt)
    {
        var at60 = Last(Fly(Pull(4.0, 90.0)));
        Assert.Equal(at60, Last(Fly(Pull(4.0, 90.0, dt: dt), dt: dt)), 1);
    }

    // In free look nothing chases, so nothing trails: the view holds its pitch on the ship.
    [Fact]
    public void FreeLookHasNoLag()
    {
        Assert.All(Fly(Pull(2.0, 90.0), freeLook: true), pitch => Assert.Equal(Chase, pitch, 4));
    }
}
