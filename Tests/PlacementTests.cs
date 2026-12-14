using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: entering and leaving the loop view, the camera's place round the plane (how high
// and how far behind it sits) moved abruptly at full Look-up framing, and panned at none. These
// simulate ShipCamera.Place without the world (no floor, no walls) for a plane whose roof is
// Height above its centre of mass, seen from Distance, and measure how far the camera's place moves
// in one frame, in the camera's own axes: in metres, and as the plane's shift on screen in degrees.
public class PlacementTests
{
    private const float Dt = 1f / 60f;
    private const double Distance = 24.0;
    private const double Height = 2.0;
    private const float Blend = 30f;

    // The owner's target: a loop turn never moves the plane on screen faster in one frame than the
    // same flight's steady parts do, or than TurnStepDeg (15 degrees a second), whichever is more.
    private const double TurnStepDeg = 0.25;
    private const double StepMargin = 0.02;

    internal sealed class Steps
    {
        // Largest one-frame move before the loop view, entering it, and leaving it: metres, degrees.
        public readonly double[] Metres = new double[3];
        public readonly double[] Degrees = new double[3];
        public readonly List<(float Arm, float Framed, Vector3D PivotUp, Vector3D Up, float Share)> Frames =
            new List<(float, float, Vector3D, Vector3D, float)>();
    }

    internal static IEnumerable<MatrixD> Flight(string name) => name switch
    {
        "slow climb 20" => Flights.Climb(20.0),
        "medium climb 45" => Flights.Climb(45.0),
        "fast climb 90" => Flights.Climb(90.0),
        "loop 120" => Flights.Loop(120.0),
        _ => throw new ArgumentException(name),
    };

    internal static Steps Fly(IEnumerable<MatrixD> flight, float framing, bool onPlanet = true, float noseUp = 0f, float noseDown = 0f)
    {
        var steps = new Steps();
        var rig = new CameraRig();
        var settings = new CameraRig.Settings
        {
            PitchMin = -60f, PitchMax = 85f, ChasePitch = -15f, ReturnToCenter = true, Framing = framing, FramingBlend = Blend,
            NoseUpDeg = noseUp, NoseDownDeg = noseDown,
        };
        var k = 0;
        var phase = 0;
        var full = false;
        Vector3D lastOffset = default, lastSight = default;
        foreach (var hull in flight)
        {
            rig.Step(new CameraRig.Input
            {
                Hull = hull,
                OnPlanet = onPlanet,
                GravityUp = onPlanet ? Vector3D.Up : hull.Up,
                Chasing = true,
                Settings = settings,
                Fresh = k == 0,
                Take = k == 0,
            }, Dt);
            var share = rig.ShipShare;
            full |= share >= 1f;
            if (phase == 0 && share > 0f)
                phase = 1;
            if (phase == 1 && full && share < 1f)
                phase = 2;

            var look = CameraMath.Direction(rig.Heading, rig.Up, rig.Pitch);
            var viewUp = Vector3D.Normalize(rig.Up - look * Vector3D.Dot(rig.Up, look));
            var right = Vector3D.Cross(look, viewUp);
            var camera = rig.PivotUp * Height - CameraMath.Direction(rig.Heading, rig.Up, CameraMath.OrbitPitch(rig.ArmPitch, 90f, Blend)) * Distance;
            var offset = new Vector3D(Vector3D.Dot(camera, right), Vector3D.Dot(camera, viewUp), Vector3D.Dot(camera, look));
            var sight = Vector3D.Normalize(-offset);
            if (k > 0)
            {
                steps.Metres[phase] = Math.Max(steps.Metres[phase], (offset - lastOffset).Length());
                steps.Degrees[phase] = Math.Max(steps.Degrees[phase],
                    MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(sight, lastSight), -1.0, 1.0))));
            }

            steps.Frames.Add((rig.ArmPitch, CameraMath.FramedPitch(rig.Pitch, framing, Blend), rig.PivotUp, rig.Up, share));
            lastOffset = offset;
            lastSight = sight;
            k++;
        }

        return steps;
    }

    public sealed class Peak
    {
        public readonly string Name;
        public readonly float Framing;
        public readonly double EntryMetres, EntryDeg, ExitMetres, ExitDeg;

        public Peak(string name, float framing, double entryMetres, double entryDeg, double exitMetres, double exitDeg)
        {
            Name = name;
            Framing = framing;
            EntryMetres = entryMetres;
            EntryDeg = entryDeg;
            ExitMetres = exitMetres;
            ExitDeg = exitDeg;
        }

        public override string ToString() => $"{Name} framing {Framing}";
    }

    // The simulation's largest one-frame moves on 2026-12-13, entering and leaving the loop view, at
    // Look-up framing 0, mid and max. Before the place had its own ease (CameraRig.PlaceEaseSeconds),
    // a slow climb at full framing moved 0.217 m (0.53 degrees) a frame entering.
    internal static readonly Peak[] Peaks =
    {
        new Peak("slow climb 20", 0f, 0.041, 0.04, 0.025, 0.01),
        new Peak("slow climb 20", 17.5f, 0.084, 0.19, 0.039, 0.08),
        new Peak("slow climb 20", 35f, 0.109, 0.26, 0.044, 0.09),
        new Peak("medium climb 45", 0f, 0.042, 0.06, 0.026, 0.02),
        new Peak("medium climb 45", 17.5f, 0.088, 0.20, 0.040, 0.08),
        new Peak("medium climb 45", 35f, 0.115, 0.27, 0.048, 0.10),
        new Peak("fast climb 90", 0f, 0.052, 0.10, 0.036, 0.04),
        new Peak("fast climb 90", 17.5f, 0.142, 0.35, 0.049, 0.10),
        new Peak("fast climb 90", 35f, 0.211, 0.53, 0.059, 0.13),
        new Peak("loop 120", 0f, 0.069, 0.12, 0.030, 0.03),
        new Peak("loop 120", 17.5f, 0.193, 0.47, 0.030, 0.03),
        new Peak("loop 120", 35f, 0.276, 0.69, 0.030, 0.03),
    };

    public static IEnumerable<object[]> AllPeaks() => Peaks.Select(p => new object[] { p });

    private static double Bound(double measured, double floor) => measured * 1.1 + floor;

    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void PlaceStaysWithinTheSimulatedBounds(Peak peak)
    {
        var steps = Fly(Flight(peak.Name), peak.Framing);
        Assert.True(steps.Metres[1] <= Bound(peak.EntryMetres, 0.005), $"entry {steps.Metres[1]:F3} m");
        Assert.True(steps.Degrees[1] <= Bound(peak.EntryDeg, 0.01), $"entry {steps.Degrees[1]:F2} deg");
        Assert.True(steps.Metres[2] <= Bound(peak.ExitMetres, 0.005), $"exit {steps.Metres[2]:F3} m");
        Assert.True(steps.Degrees[2] <= Bound(peak.ExitDeg, 0.01), $"exit {steps.Degrees[2]:F2} deg");
    }

    [Theory]
    [MemberData(nameof(AllPeaks))]
    public void NoTurnMovesThePlaceFasterThanSteadyFlight(Peak peak)
    {
        var steps = Fly(Flight(peak.Name), peak.Framing);
        var most = Math.Max(steps.Degrees[0], TurnStepDeg) + StepMargin;
        Assert.True(steps.Degrees[1] <= most, $"entry {steps.Degrees[1]:F2} deg, steady {steps.Degrees[0]:F2}");
        Assert.True(steps.Degrees[2] <= most, $"exit {steps.Degrees[2]:F2} deg, steady {steps.Degrees[0]:F2}");
    }

    // Away from a loop turn, and its place's ease after it, the camera is placed exactly as before:
    // the arm at the framed view pitch and the pivot raised along the camera's up.
    [Theory]
    [InlineData("slow climb 20", 35f)]
    [InlineData("fast climb 90", 17.5f)]
    [InlineData("loop 120", 35f)]
    public void SteadyFlightIsPlacedAsBefore(string name, float framing)
    {
        var frames = Fly(Flight(name), framing).Frames;
        var settle = (int)(CameraRig.PlaceEaseSeconds / Dt) + 1;
        var sinceTurn = int.MaxValue / 2;
        var steady = 0;
        for (var k = 0; k < frames.Count; k++)
        {
            var f = frames[k];
            sinceTurn = f.Share > 0f && f.Share < 1f ? 0 : sinceTurn + 1;
            var resting = f.Share <= 0f ? k < frames.FindIndex(x => x.Share > 0f) || sinceTurn > settle : sinceTurn > settle;
            if (!resting)
                continue;
            Assert.Equal(f.Framed, f.Arm, 3);
            Assert.True(Vector3D.Distance(f.PivotUp, f.Up) < 1e-6, $"frame {k}");
            steady++;
        }

        Assert.True(steady > 0);
    }

    [Fact]
    public void SpaceIsPlacedAsBefore()
    {
        var frames = Fly(Flights.Loop(120.0), 35f, onPlanet: false).Frames;
        Assert.All(frames, f =>
        {
            Assert.Equal(f.Framed, f.Arm, 3);
            Assert.True(Vector3D.Distance(f.PivotUp, f.Up) < 1e-6);
        });
    }
}
