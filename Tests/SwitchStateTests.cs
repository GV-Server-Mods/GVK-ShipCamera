using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Review of PR #10 (2026-12-14): state carried across a seat change, a switch of camera type or the
// gravity edge. Findings 4 (roll lag after a rover seat), 5 (INVERTED VIEW on leaving the plane
// camera) and 6 (the plane camera at the gravity edge).
public class SwitchStateTests
{
    private const float Dt = 1f / 60f;

    private static readonly CameraTypes.Framing PlaneDefaults = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);

    private static CameraRig.Input Plane(CameraRig.Input input, bool plane)
    {
        input.Settings.Plane = plane;
        if (plane)
        {
            input.Settings.ChasePitch = PlaneDefaults.ChasePitch;
            input.Settings.Framing = PlaneDefaults.LookUpFraming;
        }

        return input;
    }

    // A rolling plane: two seconds level, then rolls at 90 degrees a second, both ways, to the end.
    private static IEnumerable<MatrixD> Rolling(int frames) =>
        Flights.Segments(0.0, (0.0, 0.0, 2.0), (0.0, 90.0, 2.0), (0.0, -90.0, 2.0), (0.0, 90.0, frames / 60.0));

    // Plane camera at roll lag 0.6, then a new seat in the rover camera (or the same seat switched to
    // the rover camera and left there), roll lag set to 0, then the plane camera again: from then on
    // the picture never trails the plane.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RollLagZeroNeverLagsAfterARoverSeat(bool newSeat)
    {
        var run = TransitionTests.Fly(Rolling(600).Take(600), adjust: (frame, input) =>
        {
            var plane = frame < 180 || frame >= 420;
            input = Plane(input, plane);
            input.Settings.RollLag = frame < 180 ? 0.6f : 0f;
            input.Settings.CalmBank = CameraTypes.CalmBank(100f);
            if (newSeat && frame == 180)
                input.Take = input.Fresh = true;
            return input;
        });

        Assert.Contains(run.Behind.Take(180), behind => Math.Abs(behind) > 5.0);
        for (var k = 420; k < run.Behind.Count; k++)
            Assert.True(run.Behind[k] == 0.0, $"frame {k}: {run.Behind[k]:F2} degrees behind at roll lag 0");
    }

    // Level flight on a planet in the plane camera, then the rover camera (from Settings or a cockpit
    // tag): the INVERTED VIEW label never shows, as the craft never looped.
    [Theory]
    [InlineData("level")]
    [InlineData("level turn banked 60")]
    public void LeavingThePlaneCameraNeverShowsTheLabel(string name)
    {
        var run = TransitionTests.Fly(PlaneTests.Flight(name), adjust: (frame, input) => Plane(input, frame < 60));
        for (var k = 0; k < run.Shares.Count; k++)
            Assert.True(run.Shares[k] == 0f, $"frame {k}: the label at {run.Shares[k]:F2}");
    }

    // A loop entered while the rover camera is still easing in from the plane camera shows the label
    // again, and it fades in instead of jumping.
    [Fact]
    public void ALoopAfterLeavingThePlaneCameraShowsTheLabel()
    {
        var run = TransitionTests.Fly(Flights.Loop(120.0), adjust: (frame, input) =>
        {
            input = Plane(input, frame < 20);
            input.Settings.LevelOnly = false;
            return input;
        });

        Assert.Contains(run.Shares, share => share > 0.9f);
        for (var k = 1; k < run.Shares.Count; k++)
            Assert.True(Math.Abs(run.Shares[k] - run.Shares[k - 1]) <= Dt / CameraMath.ManeuverCutSeconds * 1.5f + 1e-4f,
                $"frame {k}: the label jumped from {run.Shares[k - 1]:F2} to {run.Shares[k]:F2}");
    }

    public static IEnumerable<object[]> EdgeCases() =>
        from crossing in new[] { "into space (0.05 g)", "onto a planet (0.25 g)" }
        from look in new[] { false, true }
        select new object[] { crossing, look };

    // The plane camera keeps the plane's up on planets and in space, so crossing the gravity edge
    // changes nothing: the view is exactly that of a flight that never crossed, the pitch trail keeps
    // running and free look keeps turning with the ship.
    [Theory]
    [MemberData(nameof(EdgeCases))]
    public void ThePlaneCameraIgnoresTheGravityEdge(string crossing, bool look)
    {
        var intoSpace = crossing.StartsWith("into space");
        TransitionTests.Run Fly(bool crosses) => TransitionTests.Fly(Flights.Segments(20.0, (30.0, 0.0, 2.0), (-20.0, 60.0, 2.0), (40.0, -30.0, 2.0)), adjust: (frame, input) =>
        {
            input = Plane(input, true);
            input.Settings.CalmBank = CameraTypes.CalmBank(100f);
            input.Settings.RollLag = 0.2f;
            var planet = crosses ? (intoSpace ? frame < 120 : frame >= 120) : intoSpace;
            input.OnPlanet = planet;
            input.GravityUp = planet ? Vector3D.Up : input.Hull.Up;
            input.FreeLook = look && frame >= 90 && frame < 200;
            input.Look = input.FreeLook ? new Vector2(0.5f, 1f) : Vector2.Zero;
            return input;
        });

        var crossed = Fly(true);
        var never = Fly(false);
        for (var k = 0; k < crossed.Pictures.Count; k++)
        {
            var a = crossed.Pictures[k];
            var b = never.Pictures[k];
            Assert.True((a.Forward - b.Forward).Length() < 1e-9 && (a.Up - b.Up).Length() < 1e-9, $"frame {k}: the view moved at the edge");
        }
    }
}
