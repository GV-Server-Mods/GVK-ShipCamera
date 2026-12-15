using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Review of PR #10, finding 2 (2026-12-14): with the look straight up or down (pitch 90 or -90) the
// camera's up seen across the look line has no length, or points the wrong way once the float pitch
// rounds to 90. These drive the pitch there through the gravity edge's ease, a switch of camera type
// both ways and the roll lag's look before aiming (CameraRig.Roll), and check the picture stays a
// number and never flips.
public class StraightUpTests
{
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper output;

    public StraightUpTests(ITestOutputHelper output) => this.output = output;

    private static readonly CameraTypes.Framing PlaneDefaults = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);

    public static IEnumerable<object[]> Cases() =>
        from path in new[] { "gravity edge rover", "gravity edge plane", "plane to rover", "rover to plane" }
        from sign in new[] { 1f, -1f }
        from lag in new[] { 0f, 0.6f }
        select new object[] { path, sign, lag };

    // Free look on from frame 30, pushed to the look limit (90 or -90) by frame 60 and held there. At
    // frame 90 the path's change: out of gravity, or a switch of camera type. Level flight, gravity
    // straight up, so the look ends exactly along both ups.
    [Theory]
    [MemberData(nameof(Cases))]
    public void LookingStraightUpOrDownNeverBreaksThePicture(string path, float sign, float lag)
    {
        var startPlane = path == "gravity edge plane" || path == "plane to rover";
        var run = TransitionTests.Fly(Enumerable.Repeat(MatrixD.Identity, 240), -90f, 90f, (frame, input) =>
        {
            var plane = path == "plane to rover" ? frame < 90 : path == "rover to plane" ? frame >= 90 : startPlane;
            input.Settings.Plane = plane;
            input.Settings.RollLag = lag;
            input.Settings.CalmBank = CameraTypes.CalmBank(100f);
            if (plane)
            {
                input.Settings.ChasePitch = PlaneDefaults.ChasePitch;
                input.Settings.Framing = PlaneDefaults.LookUpFraming;
            }

            input.FreeLook = frame >= 30;
            input.Look = frame >= 30 && frame < 60 ? new Vector2(sign * 10f, 0f) : Vector2.Zero;
            if (path.StartsWith("gravity edge") && frame >= 90)
            {
                input.OnPlanet = false;
                input.GravityUp = input.Hull.Up;
            }

            return input;
        });

        Assert.Equal(sign * 90f, run.Rig.Pitch, 3);
        for (var k = 0; k < run.Pictures.Count; k++)
        {
            var picture = run.Pictures[k];
            Assert.True(Finite(picture.Forward) && Finite(picture.Up), $"frame {k}: the picture is not a number");
            Assert.True(!double.IsNaN(run.Behind[k]) && !double.IsNaN(run.Rolls[k]), $"frame {k}: the roll is not a number");
            if (k > 0)
            {
                var turn = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(run.Pictures[k - 1].Up, picture.Up), -1.0, 1.0)));
                Assert.True(turn < 20.0, $"frame {k}: the picture's up turned {turn:F1} degrees in one frame");
            }
        }
    }

    // A camera held exactly at 90 degrees of pitch, whatever the float rounding: the picture's up is
    // the heading's back (up) or front (down), as it is a hair short of the pole.
    [Theory]
    [InlineData(90f)]
    [InlineData(-90f)]
    public void ThePoleMatchesAHairShortOfIt(float pitch)
    {
        var rig = new CameraRig();
        Fly(rig, pitch, out var atPole);
        var near = new CameraRig();
        Fly(near, pitch - Math.Sign(pitch) * 0.01f, out var shortOf);
        output.WriteLine($"{atPole} against {shortOf}");
        Assert.True(Vector3D.Dot(atPole, shortOf) > 0.999, $"{atPole} against {shortOf}");
    }

    private static void Fly(CameraRig rig, float pitch, out Vector3D viewUp)
    {
        var settings = new CameraRig.Settings { PitchMin = -90f, PitchMax = 90f, ChasePitch = PlaneDefaults.ChasePitch, Plane = true, RollLag = 0.2f, CalmBank = CameraTypes.CalmBank(100f) };
        for (var frame = 0; frame < 10; frame++)
        {
            rig.Step(new CameraRig.Input { Hull = MatrixD.Identity, OnPlanet = true, GravityUp = Vector3D.Up, Chasing = true, FreeLook = true, Settings = settings, Fresh = frame == 0, Take = frame == 0 }, Dt);
            rig.Pitch = pitch;
        }

        viewUp = rig.ViewUp;
    }

    private static bool Finite(Vector3D v) =>
        !double.IsNaN(v.X) && !double.IsNaN(v.Y) && !double.IsNaN(v.Z) && !double.IsInfinity(v.X) && !double.IsInfinity(v.Y) && !double.IsInfinity(v.Z);
}
