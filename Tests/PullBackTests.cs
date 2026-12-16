using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: speed pull-back in the plane camera. These fly modelled planes with a speed
// profile and place the camera as ShipCamera.Place does over flat ground (the floor pitch, the arm,
// the raise above the ground floor), with the zoom's distance Base: the distance must follow the
// speed's S-curve with no step or jerk, stay inside its caps, keep above the ground floor, and at
// pull-back 0 be exactly the distance without it.
public class PullBackTests
{
    private const float Dt = 1f / 60f;
    // The zoom's distance (metres), the world's top speed (m/s, the game's default) and the ground
    // floor (Config.GroundFloor's default).
    private const double Base = 24.0;
    private const double Top = 100.0;
    private const float Floor = 2.5f;
    // The pull-back's metre cap (ShipCamera passes CameraMath.PullBackMaxMetres).
    private const double MaxDistance = CameraMath.PullBackMaxMetres;
    private const float Blend = 30f;
    private const double PlanetRadius = 60000.0;

    // The most the pull-back moves the camera along its arm, per second, as a share of Base times
    // the setting: a sudden change of the whole share eases at up to 2/e of it a second (0.74).
    private const double MostRate = 0.75;
    // The most that rate changes in one frame (no jerk): a sudden change starts at 4 a second
    // squared (omega squared, omega = 2 / PullBackSeconds).
    private const double MostRateChange = 4.0 * Dt * 1.01;

    private readonly ITestOutputHelper output;

    public PullBackTests(ITestOutputHelper output) => this.output = output;

    private static readonly float[] Settings = { 0f, 10f, 25f, 50f };

    internal sealed class Pass
    {
        public readonly List<double> Speeds = new List<double>();
        public readonly List<double> Shares = new List<double>();
        public readonly List<double> Distances = new List<double>();
        // The camera's height above the ground.
        public readonly List<double> Heights = new List<double>();
        // How far the ground floor bent the arm up this frame, in degrees.
        public readonly List<double> Bends = new List<double>();
    }

    // Speeds by frame, m/s.
    private static Func<int, double> Steady(double speed) => _ => speed;

    // Flies the plane, its speed and its height above flat ground (it climbs and dives with its nose).
    // Optional: the zoom's distance, free look (a step a frame, null when Alt is up), the frames in the
    // plane camera (the rover camera's framing otherwise, and no pull-back, as ShipCamera.Place), and
    // the frames a new seat is taken on.
    internal static Pass Fly(IEnumerable<MatrixD> flight, Func<int, double> speed, float percent, double altitude = 300.0, double top = Top,
        double zoomDistance = Base, Func<int, Vector2?> look = null, Func<int, bool> plane = null, Func<int, bool> newSeat = null)
    {
        var pass = new Pass();
        var rig = new CameraRig();
        var framing = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);
        var share = default(CameraMath.Smoothed);
        var center = new Vector3D(0.0, -PlanetRadius, 0.0);
        var k = 0;
        foreach (var hull in flight)
        {
            var inPlane = plane?.Invoke(k) ?? true;
            var settings = new CameraRig.Settings
            {
                PitchMin = -60f, PitchMax = 85f, ChasePitch = inPlane ? framing.ChasePitch : -15f, ReturnToCenter = true,
                Framing = inPlane ? framing.LookUpFraming : 20f, FramingBlend = Blend, Plane = inPlane,
            };
            var step = look?.Invoke(k);
            var seat = k == 0 || (newSeat?.Invoke(k) ?? false);
            rig.Step(new CameraRig.Input { Hull = hull, OnPlanet = true, GravityUp = Vector3D.Up, Chasing = true, FreeLook = step.HasValue, Look = step ?? Vector2.Zero, Settings = settings, Fresh = seat, Take = seat }, Dt);
            var v = speed(k);
            altitude += v * hull.Forward.Y * Dt;
            var target = CameraMath.RoomForPullBack(inPlane ? CameraMath.PullBackTarget(v, top, percent) : 0.0, zoomDistance, MaxDistance);
            var pulled = CameraMath.StepPullBack(ref share, target, Dt, seat);
            var distance = CameraMath.PulledBack(zoomDistance, pulled, MaxDistance);

            // ShipCamera.Place and FloorPitch over flat ground.
            var pivot = new Vector3D(0.0, altitude, 0.0);
            var drop = Math.Min(distance + Floor, altitude);
            var floorPitch = CameraMath.FloorPitch(drop - Floor, distance);
            var orbit = CameraMath.Direction(rig.Heading, rig.Up, CameraMath.OrbitPitch(rig.ArmPitch, floorPitch, Blend));
            var camera = CameraMath.RaiseAboveGround(pivot - orbit * distance, center, PlanetRadius, Floor);

            pass.Speeds.Add(v);
            pass.Shares.Add(pulled);
            pass.Distances.Add(distance);
            pass.Heights.Add((camera - center).Length() - PlanetRadius);
            pass.Bends.Add(rig.ArmPitch - CameraMath.OrbitPitch(rig.ArmPitch, floorPitch, Blend));
            k++;
        }

        return pass;
    }

    // The speed falls as the nose climbs and rises as it dives (g along the flight line).
    private static Func<int, double> WithGravity(IEnumerable<MatrixD> flight, double start)
    {
        var speeds = new List<double>();
        var v = start;
        foreach (var hull in flight)
        {
            speeds.Add(v);
            v = Math.Max(20.0, v - 9.81 * hull.Forward.Y * Dt);
        }

        return k => speeds[Math.Min(k, speeds.Count - 1)];
    }

    private static IEnumerable<MatrixD> Level(double seconds) => Flights.Segments(0.0, (0.0, 0.0, seconds));

    // Each flight: its path, speeds and starting height.
    public static IEnumerable<object[]> Names() => new[]
    {
        "accelerate", "brake", "boost pulse", "loop at speed", "knife edge", "split-S", "low pass", "pull up from low",
    }.Select(n => new object[] { n });

    private static Pass Flight(string name, float percent)
    {
        switch (name)
        {
            case "accelerate":
                // From a standstill to the top speed in 8 seconds, then held (the follow settles to
                // the last millionth in about 8 seconds).
                return Fly(Level(18.0), k => Math.Min(Top, Top * k * Dt / 8.0), percent);
            case "brake":
                // Top speed, then down to 20 m/s in 2 seconds.
                return Fly(Level(14.0), k => k < 120 ? Top : Math.Max(20.0, Top - (k - 120) * Dt * 40.0), percent);
            case "boost pulse":
                // 60 m/s, a second at the top speed, sudden both ways (the worst case), back to 60.
                return Fly(Level(8.0), k => k >= 120 && k < 180 ? Top : 60.0, percent);
            case "loop at speed":
                return Fly(Flights.Loop(120.0), WithGravity(Flights.Loop(120.0), Top), percent);
            case "knife edge":
                return Fly(Flights.KnifeEdge(), Steady(90.0), percent);
            case "split-S":
                return Fly(Flights.SplitS(120.0), WithGravity(Flights.SplitS(120.0), 80.0), percent, 600.0);
            case "low pass":
                // Four metres off the ground at the top speed.
                return Fly(Level(6.0), Steady(Top), percent, 4.0);
            case "pull up from low":
                return Fly(Flights.Climb(45.0), WithGravity(Flights.Climb(45.0), Top), percent, 4.0);
            default:
                throw new ArgumentException(name);
        }
    }

    // ---- The curve ----

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(25.0, 0.0)]
    [InlineData(62.5, 0.5)]
    [InlineData(100.0, 1.0)]
    [InlineData(250.0, 1.0)]
    public void TheShareFollowsTheSpeedsSCurve(double speed, double expected)
    {
        // expected is the S-curve, 0 to 1: the share is it times the setting.
        Assert.InRange(CameraMath.PullBackTarget(speed, Top, 50f), expected / 2.0 - 1e-9, expected / 2.0 + 1e-9);
        Assert.InRange(CameraMath.PullBackTarget(speed, Top, 25f), expected / 4.0 - 1e-9, expected / 4.0 + 1e-9);
        // A faster world (a speed mod) moves the whole curve.
        Assert.InRange(CameraMath.PullBackTarget(speed * 3.0, Top * 3.0, 50f), expected / 2.0 - 1e-9, expected / 2.0 + 1e-9);
    }

    [Fact]
    public void NothingBelowTheStartAndNothingAtZero()
    {
        for (var speed = 0.0; speed <= Top * CameraMath.PullBackStartShare; speed += 0.5)
            Assert.Equal(0.0, CameraMath.PullBackTarget(speed, Top, 50f));
        foreach (var speed in new[] { 0.0, 50.0, 100.0, 1000.0 })
            Assert.Equal(0.0, CameraMath.PullBackTarget(speed, Top, 0f));
        Assert.Equal(0.0, CameraMath.PullBackTarget(double.NaN, Top, 50f));
        Assert.Equal(0.0, CameraMath.PullBackTarget(100.0, Top, float.NaN));
    }

    // No world top speed (0, NaN, infinite): the game's default 100 m/s.
    [Theory]
    [InlineData(0.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnUnreadableTopSpeedUsesTheDefault(double top) =>
        Assert.Equal(CameraMath.PullBackTarget(62.5, CameraMath.PullBackFallbackSpeed, 50f), CameraMath.PullBackTarget(62.5, top, 50f));

    // A sudden change eases: 63% in 1.1 seconds, 90% in 1.9, and never past it from rest.
    [Fact]
    public void ASuddenChangeEasesOverASecondOrTwo()
    {
        var share = default(CameraMath.Smoothed);
        var at = new double[241];
        for (var k = 1; k <= 240; k++)
            at[k] = CameraMath.StepPullBack(ref share, 1.0, Dt, false);
        output.WriteLine($"0.5 s {at[30]:F3}, 1.1 s {at[66]:F3}, 1.9 s {at[114]:F3}, 3 s {at[180]:F3}, 4 s {at[240]:F3}");
        Assert.InRange(at[66], 0.62, 0.66);
        Assert.InRange(at[114], 0.89, 0.92);
        Assert.True(at.All(v => v <= 1.0));
        for (var k = 2; k <= 240; k++)
            Assert.True(at[k] >= at[k - 1]);
    }

    // Owner, 2026-12-14, after flying it: twice the zoom's distance was excessive. Over 50% (a saved
    // file or a caller) counts as 50%: the share tops out at half the distance, 1.5 times the zoom's.
    [Fact]
    public void OverFiftyIsFifty()
    {
        Assert.Equal(CameraMath.PullBackMax, CameraTypes.PullBackIn(100f));
        Assert.Equal(CameraMath.PullBackMax, CameraTypes.PullBackIn(80f));
        Assert.Equal(25f, CameraTypes.PullBackIn(25f));
        Assert.Equal(0.5, CameraMath.PullBackTarget(Top, Top, 100f));
        Assert.Equal(0.5, CameraMath.PullBackTarget(Top, Top, 50f));
    }

    // Without a share the distance is the zoom's, exactly; with one, at most 1.5 times it, and the
    // pull-back never takes it past 120 m (a zoom already past that keeps its own distance).
    [Fact]
    public void TheDistanceCaps()
    {
        Assert.Equal(Base, CameraMath.PulledBack(Base, 0.0, MaxDistance));
        Assert.Equal(Base * 1.25, CameraMath.PulledBack(Base, 0.25, MaxDistance));
        Assert.Equal(Base * 1.5, CameraMath.PulledBack(Base, 0.5, MaxDistance));
        Assert.Equal(Base * 1.5, CameraMath.PulledBack(Base, 1.0, MaxDistance));
        Assert.Equal(120.0, CameraMath.PulledBack(100.0, 0.5, MaxDistance));
        Assert.Equal(150.0, CameraMath.PulledBack(150.0, 0.5, MaxDistance));
    }

    // ---- Flights ----

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryFlightEasesWithNoStep(string name)
    {
        foreach (var percent in Settings)
        {
            var pass = Flight(name, percent);
            var p = percent / 100.0;
            double most = 0.0, mostRate = 0.0, mostChange = 0.0, lowest = double.MaxValue;
            for (var k = 0; k < pass.Distances.Count; k++)
            {
                var d = pass.Distances[k];
                most = Math.Max(most, d);
                lowest = Math.Min(lowest, pass.Heights[k]);
                Assert.InRange(pass.Shares[k], 0.0, p);
                Assert.InRange(d, Base, Math.Min(Base * (1.0 + p), MaxDistance) + 1e-9);
                if (percent == 0f)
                {
                    Assert.Equal(0.0, pass.Shares[k]);
                    Assert.Equal(Base, d);
                }

                if (pass.Speeds[k] <= Top * CameraMath.PullBackStartShare && k > 0 && pass.Shares[k - 1] == 0.0)
                    Assert.Equal(0.0, pass.Shares[k]);
                if (k >= 1)
                    mostRate = Math.Max(mostRate, Math.Abs(d - pass.Distances[k - 1]) / Dt);
                if (k >= 2)
                    mostChange = Math.Max(mostChange, Math.Abs(d - 2.0 * pass.Distances[k - 1] + pass.Distances[k - 2]) / (Dt * Dt));
            }

            output.WriteLine($"{name,-16} {percent,3:F0}%: farthest {most,5:F1} m, fastest {mostRate,5:F2} m/s ({mostRate / Dt * Dt / 60.0 * 100.0,4:F1} cm a frame), most change {mostChange * Dt,5:F3} m/s a frame, lowest {lowest,6:F2} m");
            Assert.True(mostRate <= MostRate * Base * p + 1e-9, $"{percent}%: {mostRate:F3} m/s");
            Assert.True(mostChange * Dt <= MostRateChange * Base * p + 1e-9, $"{percent}%: {mostChange * Dt:F4} m/s in a frame");
            Assert.True(lowest >= Floor - 1e-6, $"{percent}%: {lowest:F3} m");
        }
    }

    // Accelerating, the camera only moves back; at the top speed it settles at exactly the setting.
    [Fact]
    public void AcceleratingTheCameraOnlyMovesBack()
    {
        foreach (var percent in Settings)
        {
            var pass = Flight("accelerate", percent);
            for (var k = 1; k < pass.Shares.Count; k++)
                Assert.True(pass.Shares[k] >= pass.Shares[k - 1], $"{percent}% frame {k}");
            Assert.Equal(percent / 100.0, pass.Shares.Last());
            Assert.Equal(Base * (1.0 + percent / 100.0), pass.Distances.Last(), 9);
        }
    }

    // Braking back under the start speed, the camera comes all the way home: exactly the zoom's
    // distance again.
    [Fact]
    public void BrakingItComesAllTheWayBack()
    {
        foreach (var percent in Settings)
        {
            var pass = Flight("brake", percent);
            Assert.Equal(Base, pass.Distances.Last());
            Assert.Equal(0.0, pass.Shares.Last());
        }
    }

    // What the player sees, the zoom's distance at 24 metres: the distance at a few speeds, settled.
    [Fact]
    public void WhatThePlayerSees()
    {
        output.WriteLine("speed (share of top) | pull-back 10%, 25%, 50%: distance in metres");
        foreach (var speed in new[] { 0.25, 0.4, 0.5, 0.625, 0.75, 0.9, 1.0 })
        {
            var line = $"{speed * 100.0,5:F0}%                |";
            foreach (var percent in new[] { 10f, 25f, 50f })
                line += $" {CameraMath.PulledBack(Base, CameraMath.PullBackTarget(speed * Top, Top, percent), MaxDistance),6:F1}";
            output.WriteLine(line);
        }
    }

    // ---- Review of PR #10, finding 11 ----

    // The distance moves no faster than MostRate and its rate changes no faster than MostRateChange,
    // both scaled by the zoom's distance and the setting, except on the frames listed (a new seat
    // places the camera afresh, as on sitting).
    private void AssertEases(Pass pass, float percent, double zoomDistance, params int[] skip)
    {
        var p = percent / 100.0;
        double mostRate = 0.0, mostChange = 0.0;
        for (var k = 2; k < pass.Distances.Count; k++)
        {
            if (skip.Any(s => k >= s && k <= s + 2))
                continue;
            mostRate = Math.Max(mostRate, Math.Abs(pass.Distances[k] - pass.Distances[k - 1]) / Dt);
            mostChange = Math.Max(mostChange, Math.Abs(pass.Distances[k] - 2.0 * pass.Distances[k - 1] + pass.Distances[k - 2]) / Dt);
        }

        output.WriteLine($"{percent}% at {zoomDistance} m: fastest {mostRate:F2} m/s, most change {mostChange:F4} m/s a frame");
        Assert.True(mostRate <= MostRate * zoomDistance * p + 1e-9, $"{percent}%: {mostRate:F3} m/s");
        Assert.True(mostChange <= MostRateChange * zoomDistance * p + 1e-9, $"{percent}%: {mostChange:F4} m/s in a frame");
    }

    // Low over flat ground with free look up at the plane, accelerating from 30 m/s: as the pull-back
    // lengthens the arm, the ground floor bends it further. The camera never goes under the floor and
    // still eases.
    [Theory]
    [InlineData(25f)]
    [InlineData(50f)]
    public void AcceleratingLowWhileLookingUpRidesTheFloor(float percent)
    {
        var pass = Fly(Level(16.0), k => Math.Min(Top, 30.0 + 70.0 * Math.Max(0, k - 120) * Dt / 6.0), percent, LowAltitude,
            look: k => k < 10 ? (Vector2?)null : k < 40 ? new Vector2(LookUp / 30f, 0f) : Vector2.Zero);
        output.WriteLine($"floor bend at 2 s: {pass.Bends[120]:F2} deg, at the end: {pass.Bends.Last():F2} deg, lowest {pass.Heights.Min():F2} m");
        Assert.True(pass.Bends.Last() > pass.Bends[120] + 1.0);
        Assert.True(pass.Heights.Min() >= Floor - 1e-6, $"{pass.Heights.Min():F3} m");
        AssertEases(pass, percent, Base);
    }

    private const double LowAltitude = 9.0;
    private const float LookUp = 22f;

    // At the top speed in the plane camera, a switch to the rover camera eases the pull-back out to
    // exactly nothing (the rover camera never pulls back), and a switch back eases it in again.
    [Fact]
    public void SwitchingCameraTypeAtSpeedEasesThePullBack()
    {
        var pass = Fly(Level(24.0), Steady(Top), 50f, plane: k => k < 480 || k >= 960);
        Assert.Equal(0.5, pass.Shares[479], 6);
        Assert.Equal(0.0, pass.Shares[959]);
        Assert.Equal(Base, pass.Distances[959]);
        Assert.Equal(0.5, pass.Shares.Last(), 6);
        AssertEases(pass, 50f, Base);
    }

    // A new seat at the top speed takes the pull-back at once, as sitting places the camera afresh,
    // and eases from there.
    [Fact]
    public void ANewSeatAtSpeedStartsAtItsPullBack()
    {
        var pass = Fly(Level(12.0), k => k < 300 ? 20.0 : Top, 50f, newSeat: k => k == 300);
        Assert.Equal(0.0, pass.Shares[299]);
        Assert.Equal(0.5, pass.Shares[300]);
        Assert.Equal(Base * 1.5, pass.Distances[300], 9);
        AssertEases(pass, 50f, Base, 300);
    }

    // A zoom out near or past 120 m: accelerating to the top speed, the pull-back stops at 120 m
    // (90 m of zoom) or adds nothing (150 m), and only ever moves the camera back.
    [Theory]
    [InlineData(90.0, 120.0)]
    [InlineData(150.0, 150.0)]
    public void AtALargeZoomThePullBackStopsAt120Metres(double zoomDistance, double farthest)
    {
        var pass = Fly(Level(18.0), k => Math.Min(Top, Top * k * Dt / 8.0), 50f, zoomDistance: zoomDistance);
        Assert.All(pass.Distances, d => Assert.InRange(d, zoomDistance, farthest + 1e-9));
        Assert.Equal(farthest, pass.Distances.Last(), 9);
        for (var k = 1; k < pass.Distances.Count; k++)
            Assert.True(pass.Distances[k] >= pass.Distances[k - 1], $"frame {k}");
        AssertEases(pass, 50f, zoomDistance);
    }
}
