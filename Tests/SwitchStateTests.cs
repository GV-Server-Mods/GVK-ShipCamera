using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Review of PR #10 (2026-12-14): state carried across a seat change, a switch of camera type or the
// gravity edge. Finding 4: roll lag after a rover seat.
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
}
