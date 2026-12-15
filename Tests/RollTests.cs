using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: plane mode phase 3, roll lag and bank share (CameraRig.Roll). These fly the
// modelled planes on a planet in the plane camera over a sweep of roll lag (0, 0.2, 0.6 seconds) and
// bank share (0, 50, 75, 100 percent) and read the picture as ShipCamera places it (ViewUp). Speeds
// are degrees a second; a "change" is the largest change of the picture's spin in one frame.
public class RollTests
{
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper output;

    public RollTests(ITestOutputHelper output) => this.output = output;

    private static readonly CameraTypes.Framing PlaneDefaults = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);

    private static readonly float[] Lags = { 0f, 0.2f, 0.6f };
    private static readonly float[] Shares = { 0f, 50f, 75f, 100f };

    private static IEnumerable<(float Lag, float Share)> Sweep() =>
        Lags.SelectMany(lag => Shares.Select(share => (lag, share)));

    internal static IEnumerable<MatrixD> Flight(string name) => name switch
    {
        "slow roll" => Flights.KnifeEdge(30.0, 45.0, 2.0),
        "snap roll" => Flights.Segments(0.0, (0.0, 360.0, 1.0), (0.0, 0.0, 1.5)),
        "roll reversal" => Flights.Segments(0.0, (0.0, 180.0, 0.4), (0.0, -180.0, 0.8), (0.0, 180.0, 0.4), (0.0, 0.0, 1.5)),
        "split-S at 180" => Flights.SplitS(180.0),
        "dive 85 rolled" => Flights.Dive(120.0, 30.0),
        _ => PlaneTests.Flight(name),
    };

    // Every flight: the phase 3 list (slow roll, snap roll, barrel roll, roll reversal, loop, split-S,
    // knife edge, vertical climb and dive) and the plane camera's own (PlaneTests).
    private static readonly string[] AllFlights =
    {
        "slow roll", "snap roll", "roll reversal", "split-S at 180", "dive 85 rolled",
        "level", "level turn banked 60", "climb 45", "climb 90", "dive 120", "dive 180", "loop 120", "loop 180",
        "loop banked 15", "barrel roll 90", "barrel roll 360", "split-S 120", "split-S rolled 165", "knife edge",
        "knife edge slow", "inverted",
    };

    public static IEnumerable<object[]> Names() => AllFlights.Select(n => new object[] { n });

    // The rolls at 360 degrees a second: a snap roll and two barrel rolls.
    private static readonly string[] FastRolls = { "snap roll", "barrel roll 360" };

    internal static TransitionTests.Run Fly(IEnumerable<MatrixD> flight, float lag, float share, Func<int, CameraRig.Input, CameraRig.Input> adjust = null) =>
        TransitionTests.Fly(flight, adjust: (frame, input) =>
        {
            input.Settings.Plane = true;
            input.Settings.ChasePitch = PlaneDefaults.ChasePitch;
            input.Settings.Framing = PlaneDefaults.LookUpFraming;
            input.Settings.RollLag = lag;
            input.Settings.CalmBank = CameraTypes.CalmBank(share);
            return adjust == null ? input : adjust(frame, input);
        });

    // The signed angle in degrees from a to b about axis, both seen across it.
    private static double Angle(Vector3D a, Vector3D b, Vector3D axis)
    {
        a -= axis * Vector3D.Dot(a, axis);
        b -= axis * Vector3D.Dot(b, axis);
        return MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(Vector3D.Cross(a, b), axis), Vector3D.Dot(a, b)));
    }

    // The picture's roll speed about its look line, and the plane's seen along the same line (the
    // picture without roll lag or bank share).
    // Measured as the turn of the up across the look line, so a level picture that yaws while it
    // looks down doesn't count as rolling.
    private static double PictureRoll(TransitionTests.Run run, int k) =>
        k < 1 ? 0.0 : Angle(run.Pictures[k - 1].Up, run.Pictures[k].Up, run.Pictures[k].Forward) / Dt;

    private static double ViewRoll(TransitionTests.Run run, int k) =>
        k < 1 ? 0.0 : Angle(run.Views[k - 1].Up, run.Views[k].Up, run.Views[k].Forward) / Dt;

    // The bank against the horizon about the look line: the picture's and the plane's.
    private static double PictureBank(TransitionTests.Run run, int k) => Angle(Vector3D.Up, run.Pictures[k].Up, run.Pictures[k].Forward);

    private static double PlaneBank(TransitionTests.Run run, int k) => Angle(Vector3D.Up, run.Views[k].Up, run.Views[k].Forward);

    private static double MostPictureChange(TransitionTests.Run run, int from = 2)
    {
        var most = 0.0;
        for (var k = Math.Max(2, from); k < run.Pictures.Count; k++)
            most = Math.Max(most, (TransitionTests.Spin(run.Pictures[k - 1], run.Pictures[k]) - TransitionTests.Spin(run.Pictures[k - 2], run.Pictures[k - 1])).Length());
        return most;
    }

    // ---- Off is the camera before ----

    // Roll lag 0 and bank share 100: the picture is the camera before, bit for bit, every flight.
    [Theory]
    [MemberData(nameof(Names))]
    public void LagZeroAndFullBankIsTheCameraBefore(string name)
    {
        var run = Fly(Flight(name), 0f, 100f);
        for (var k = 0; k < run.Views.Count; k++)
            Assert.Equal(run.Views[k], run.Pictures[k]);
    }

    // The rover camera and its loop view (INVERTED VIEW) never roll, whatever the two settings say,
    // and the mouse's steering axes stay the rover's.
    [Theory]
    [MemberData(nameof(Names))]
    public void TheRoverIsUntouched(string name)
    {
        var plain = TransitionTests.Fly(Flight(name));
        var run = TransitionTests.Fly(Flight(name), adjust: (frame, input) =>
        {
            input.Settings.RollLag = CameraTypes.RollLagMax;
            input.Settings.CalmBank = 1f;
            return input;
        });
        Assert.Equal(plain.Entries, run.Entries);
        for (var k = 0; k < run.Views.Count; k++)
        {
            Assert.Equal(plain.Views[k], run.Views[k]);
            Assert.Equal(run.Views[k], run.Pictures[k]);
            Assert.Equal(plain.Shares[k], run.Shares[k]);
            // The mouse steers as before too (rover steering is not the picture's).
            Assert.Equal(0.0, run.Rolls[k]);
            Assert.Equal(plain.Steering[k], run.Steering[k]);
            Assert.Equal(plain.SteerUps[k], run.SteerUps[k]);
        }
    }

    // In space there is no horizon: bank share does nothing there, and the picture is the plane's.
    [Theory]
    [MemberData(nameof(Names))]
    public void InSpaceTheBankIsThePlanes(string name)
    {
        foreach (var share in Shares)
        {
            var run = Fly(Flight(name), 0f, share, (frame, input) =>
            {
                input.OnPlanet = false;
                return input;
            });
            for (var k = 0; k < run.Views.Count; k++)
                Assert.Equal(run.Views[k], run.Pictures[k]);
        }
    }

    // ---- Steering ----

    // Owner, 2026-12-14: the mouse steers by the screen. The view's direction and the rig's up are the
    // same frame for frame at every setting; the mouse's axes are the plane's own wings and up turned
    // about the nose by the picture's roll, so at bank share 100% and roll lag 0 they are exactly the
    // plane's axes and the plane flies exactly as before.
    [Theory]
    [MemberData(nameof(Names))]
    public void AimNeverChangesAndSteeringFollowsThePicture(string name)
    {
        var plain = Fly(Flight(name), 0f, 100f);
        for (var k = 0; k < plain.Views.Count; k++)
        {
            Assert.Equal(0.0, plain.Rolls[k]);
            Assert.True(Vector3D.Distance(plain.Steering[k], plain.Hulls[k].Right) < 1e-6, $"frame {k}");
            Assert.True(Vector3D.Distance(plain.SteerUps[k], plain.Hulls[k].Up) < 1e-6, $"frame {k}");
        }

        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight(name), lag, share);
            for (var k = 0; k < run.Views.Count; k++)
            {
                Assert.Equal(plain.Views[k], run.Views[k]);
                Assert.Equal(plain.Ups[k], run.Ups[k]);
                Assert.Equal(run.Views[k].Forward, run.Pictures[k].Forward);
                var hull = run.Hulls[k];
                Assert.True(Vector3D.Distance(run.Steering[k], Turn(hull.Right, hull.Forward, run.Rolls[k])) < 1e-6, $"lag {lag} share {share} frame {k}");
                Assert.True(Vector3D.Distance(run.SteerUps[k], Turn(hull.Up, hull.Forward, run.Rolls[k])) < 1e-6, $"lag {lag} share {share} frame {k}");
                // The picture's roll from the plane's, measured on screen.
                Assert.InRange(Math.Abs(Angle(run.Views[k].Up, run.Pictures[k].Up, run.Views[k].Forward) - run.Rolls[k]), 0.0, 1e-6);
            }
        }
    }

    // v turned by degrees about axis, right-handed.
    internal static Vector3D Turn(Vector3D v, Vector3D axis, double degrees)
    {
        var angle = MathHelper.ToRadians(degrees);
        return v * Math.Cos(angle) + Vector3D.Cross(axis, v) * Math.Sin(angle) + axis * (Vector3D.Dot(axis, v) * (1.0 - Math.Cos(angle)));
    }

    // ---- Bank share ----

    // Held at a steady bank below BankFadeStartDeg, level flight, the picture banks by the share of the
    // plane's bank, at every roll lag once it has caught up.
    [Theory]
    [InlineData(10.0)]
    [InlineData(30.0)]
    [InlineData(45.0)]
    [InlineData(-40.0)]
    public void ASteadyBankIsTheShare(double bank)
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flights.Segments(bank, (0.0, 0.0, 3.0)), lag, share);
            for (var k = 60; k < run.Pictures.Count; k++)
            {
                var plane = PlaneBank(run, k);
                Assert.InRange(Math.Abs(plane), Math.Abs(bank) * 0.98, Math.Abs(bank) * 1.02);
                Assert.InRange(PictureBank(run, k) / plane, share / 100.0 - 1e-4, share / 100.0 + 1e-4);
            }
        }
    }

    // The same while the plane rolls slowly to 45 and back (the slow roll), once roll lag has
    // caught up: the share every frame within a degree, plus what the lag trails at 30 a second.
    [Fact]
    public void ASlowRollIsTheShare()
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight("slow roll"), lag, share);
            for (var k = 1; k < run.Pictures.Count; k++)
            {
                var expected = PlaneBank(run, k) * share / 100.0;
                Assert.InRange(PictureBank(run, k), expected - 1.0 - 30.0 * lag, expected + 1.0 + 30.0 * lag);
            }
        }
    }

    // The fade to full follow: straight up or down and upside down the picture banks as the plane
    // does, so a loop, a climb and a dive show no roll at all and the bank is whole when inverted.
    [Theory]
    [InlineData("loop 120")]
    [InlineData("loop 180")]
    [InlineData("climb 90")]
    [InlineData("dive 120")]
    [InlineData("dive 180")]
    public void WingsLevelLoopsNeverRoll(string name)
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight(name), lag, share);
            for (var k = 0; k < run.Pictures.Count; k++)
                Assert.True(Vector3D.Distance(run.Views[k].Up, run.Pictures[k].Up) < 1e-6, $"lag {lag} share {share} frame {k}");
        }
    }

    [Fact]
    public void UpsideDownTheBankIsWhole()
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight("inverted"), lag, share);
            var held = run.Pictures.Count - 60 - 3 * 60 / 2;
            Assert.InRange(Math.Abs(PictureBank(run, held)), 179.9, 180.0);
        }
    }

    // ---- Roll lag ----

    // The lag angle never passes the cap (RollCapDeg) by more than the first moment of a fast roll.
    [Theory]
    [MemberData(nameof(Names))]
    public void TheLagIsCapped(string name)
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight(name), lag, share);
            Assert.True(run.Behind.Max(Math.Abs) <= CameraRig.RollCapDeg + LagCapOverDeg, $"lag {lag} share {share}: {run.Behind.Max(Math.Abs):F1}");
            if (lag == 0f)
                Assert.All(run.Behind, behind => Assert.Equal(0.0, behind));
        }
    }

    // 2026-12-14: the most the lag passed RollCapDeg (4.4 degrees, at bank share 50 in a 360 degree a
    // second roll, where the fade to the whole bank speeds the picture's target up faster than the
    // follow stiffens).
    private const double LagCapOverDeg = 5.0;

    // A steady roll at 30 degrees a second trails by about the lag (RollCapDeg * tanh(rate * lag /
    // RollCapDeg): 6.0 degrees at 0.2 seconds, 17.1 at 0.6), and
    // after the roll stops the picture settles within a degree of the plane in SettleSeconds * lag.
    [Theory]
    [InlineData(0.2f)]
    [InlineData(0.6f)]
    public void TheLagSettles(float lag)
    {
        var run = Fly(Flights.Segments(0.0, (0.0, 30.0, 2.0), (0.0, 0.0, 3.0)), lag, 100f);
        // Steady before the stop: the lag angle is the lag in seconds times the rate.
        var way = Math.Sign(run.Behind[119]);
        var steady = CameraRig.RollCapDeg * Math.Tanh(30.0 * lag / CameraRig.RollCapDeg);
        Assert.InRange(Math.Abs(run.Behind[119]), steady * 0.98, steady * 1.02);
        var stopped = Enumerable.Range(120, run.Pictures.Count - 120).First(k => Math.Abs(ViewRoll(run, k)) < 1e-6);
        var settled = Enumerable.Range(stopped, run.Pictures.Count - stopped).First(k => Enumerable.Range(k, run.Pictures.Count - k).All(j => Math.Abs(run.Behind[j]) < 1.0));
        var seconds = (settled - stopped) * Dt;
        output.WriteLine($"lag {lag}: settled within a degree {seconds:F2} s after the roll stopped");
        Assert.True(seconds <= SettleSeconds * lag, $"{seconds:F2} s");

        // Critically damped: it never swings past the plane.
        for (var k = stopped; k < run.Behind.Count; k++)
            Assert.True(way * run.Behind[k] >= -1e-6, $"frame {k}: {run.Behind[k]:F3}");
    }

    // 2026-12-14: within a degree 0.23 s after a 30 degree a second roll stops at lag 0.2, 1.13 s
    // at 0.6.
    private const double SettleSeconds = 2.0;

    // ---- No flips, no jerks ----

    // A roll one way never rolls the picture the other way, at any setting: against the horizon, the
    // picture's bank never steps back in a frame at bank share 50 and up. At bank share 0 with roll
    // lag it settles back a hair after the roll: the follow, which stiffens in a fast roll, passes
    // the level picture by a little, and a level picture that yaws while it looks down turns a
    // little about its look line, which the lag follows too.
    [Theory]
    [InlineData("snap roll")]
    [InlineData("barrel roll 90")]
    [InlineData("barrel roll 360")]
    public void ARollNeverRollsThePictureBack(string name)
    {
        foreach (var (lag, share) in Sweep())
        {
            var run = Fly(Flight(name), lag, share);
            var way = Math.Sign(Enumerable.Range(1, run.Views.Count - 1).Sum(k => BankStep(run.Views, k)));
            var back = 0.0;
            for (var k = 1; k < run.Pictures.Count; k++)
            {
                var step = way * BankStep(run.Pictures, k);
                if (step < 0.0)
                    back -= step;
                if (share >= 50f)
                    Assert.True(step / Dt > -0.2, $"lag {lag} share {share} frame {k}: {step / Dt:F2}");
                else
                    Assert.True(step / Dt > -BackRollSpeed, $"lag {lag} share {share} frame {k}: {step / Dt:F1}");
            }

            Assert.True(back <= (share >= 50f ? 0.02 : BackRollDeg), $"lag {lag} share {share}: {back:F2} degrees back");
        }
    }

    // 2026-12-14, bank share 0: at most 4.6 degrees a second, 2.7 degrees in all, after two barrel
    // rolls at 360 degrees a second with roll lag 0.6.
    private const double BackRollSpeed = 5.0;
    private const double BackRollDeg = 3.0;

    // One frame's change of the bank against the horizon, across the half turn.
    private static double BankStep(List<MatrixD> views, int k)
    {
        var step = Angle(Vector3D.Up, views[k].Up, views[k].Forward) - Angle(Vector3D.Up, views[k - 1].Up, views[k - 1].Forward);
        return step - 360.0 * Math.Round(step / 360.0);
    }

    // The flight target (TransitionTests.NoFlightJerksTheCamera): the picture's spin never changes in
    // one frame by more than 15 degrees a second beyond the plane's own largest change. It holds at
    // every lag for bank share 50 and up in every flight but the rolls at 360 degrees a second.
    // Bank share 0 and the fast rolls pass the fade from a calm bank to the whole one quickly
    // (BankFadeStartDeg); FastRollChange pins those.
    [Theory]
    [MemberData(nameof(Names))]
    public void NoFlightJerksThePicture(string name)
    {
        if (FastRolls.Contains(name))
            return;

        var bad = new List<string>();
        foreach (var (lag, share) in Sweep().Where(s => s.Share >= 50f))
        {
            var run = Fly(Flight(name), lag, share);
            var change = MostPictureChange(run);
            if (change > run.PlaneChange() + 15.0)
                bad.Add($"lag {lag} share {share}: {change:F1} against the plane's {run.PlaneChange():F1}");
        }

        foreach (var line in bad)
            output.WriteLine($"{name}: {line}");
        Assert.Empty(bad);
    }

    // The largest change at each bank share in any flight, at any lag (2026-12-14, with 10% room:
    // 116.9, 61.3, 37.1 and 17.8, all in the rolls at 360 degrees a second). Bank share 0 turns the
    // picture from level to upside down in the plane's last 135 degrees of a roll, up to 2.2 times
    // as fast as the plane (50: 1.7 times, 75: 1.35).
    [Theory]
    [InlineData(0f, 129.0)]
    [InlineData(50f, 68.0)]
    [InlineData(75f, 41.0)]
    [InlineData(100f, 20.0)]
    public void FastRollChange(float share, double most)
    {
        foreach (var name in AllFlights)
        {
            foreach (var lag in Lags)
            {
                var run = Fly(Flight(name), lag, share);
                var change = MostPictureChange(run);
                Assert.True(change <= most, $"{name} lag {lag}: {change:F1}");
            }
        }
    }

    // ---- Easing ----

    // A change of bank share while banked eases over about a second: no jump, and the picture's spin
    // changes by less than the flight target (15 degrees a second in a frame; 8.8 for 40 degrees of
    // bank, 2026-12-14). 97% there after one second.
    [Theory]
    [InlineData(100f, 0f)]
    [InlineData(0f, 100f)]
    [InlineData(75f, 50f)]
    public void ABankShareChangeEases(float from, float to)
    {
        const int at = 90;
        var run = Fly(Flights.Segments(40.0, (0.0, 0.0, 3.0)), 0f, from, (frame, input) =>
        {
            if (frame >= at)
                input.Settings.CalmBank = CameraTypes.CalmBank(to);
            return input;
        });
        var plane = PlaneBank(run, at - 1);
        var start = plane * from / 100.0;
        var end = plane * to / 100.0;
        Assert.InRange(PictureBank(run, at - 1), start - 1e-3, start + 1e-3);
        for (var k = at; k < run.Pictures.Count; k++)
            Assert.InRange(Math.Abs(PictureBank(run, k) - PictureBank(run, k - 1)), 0.0, Math.Abs(end - start) * 0.04 + 1e-6);
        var second = PictureBank(run, at + 59);
        Assert.InRange((second - start) / (end - start), 0.97, 1.0 + 1e-6);
        Assert.True(MostPictureChange(run, at) <= 15.0, $"{MostPictureChange(run, at):F2}");
    }

    // A change of roll lag in the middle of a barrel roll: no jump in the picture's spin.
    [Theory]
    [InlineData(0f, 0.6f)]
    [InlineData(0.6f, 0f)]
    [InlineData(0.2f, 0.6f)]
    public void ARollLagChangeEases(float from, float to)
    {
        const int at = 120;
        var run = Fly(Flight("barrel roll 90"), from, 100f, (frame, input) =>
        {
            if (frame >= at)
                input.Settings.RollLag = to;
            return input;
        });
        Assert.True(MostPictureChange(run) <= run.PlaneChange() + 15.0, $"{MostPictureChange(run):F1}");
    }

    // Switching Camera type at the default roll lag and bank share 75% (the default before
    // 2026-12-14, a calmer bank than the default 100%) still eases with no flip
    // (PlaneTests.SwitchingTypeEasesWithoutAFlip, read on the picture).
    [Theory]
    [MemberData(nameof(Names))]
    public void SwitchingTypeEasesWithoutAFlip(string name)
    {
        if (FastRolls.Contains(name))
            return;

        var frames = Flight(name).Count();
        var bad = new List<string>();
        foreach (var toPlane in new[] { true, false })
        {
            for (var at = 10; at < frames - 60; at += 10)
            {
                var run = Switched(name, toPlane, at);
                var change = MostPictureChange(run);
                if (change > run.PlaneChange() + 15.0)
                    bad.Add($"{(toPlane ? "to plane" : "to rover")} at {at}: {change:F1} against the plane's {run.PlaneChange():F1}");
                if (!toPlane)
                {
                    for (var k = at + SwitchSettleFrames; k < run.Views.Count; k++)
                    {
                        if (run.Views[k] != run.Pictures[k])
                            bad.Add($"to rover at {at}: still rolled at frame {k}");
                    }
                }
            }
        }

        foreach (var line in bad.Take(20))
            output.WriteLine($"{name}: {line}");
        Assert.Empty(bad);
    }

    // Back in the rover camera, roll lag and bank share have eased out to exactly off by then.
    private const int SwitchSettleFrames = 150;

    private static readonly CameraTypes.Framing Rover = new CameraTypes.Framing { PivotLevel = 100f, ChasePitch = -15f, LookUpFraming = 20f };

    private static TransitionTests.Run Switched(string name, bool toPlane, int at)
    {
        var share = 0f;
        return TransitionTests.Fly(Flight(name), adjust: (frame, input) =>
        {
            var plane = frame >= at ? toPlane : !toPlane;
            share = CameraTypes.StepShare(share, plane, Dt, input.Fresh);
            var framing = CameraTypes.Mix(Rover, PlaneDefaults, share);
            input.Settings.Plane = plane;
            input.Settings.ChasePitch = framing.ChasePitch;
            input.Settings.Framing = framing.LookUpFraming;
            input.Settings.FramingBlend = 30f;
            input.Settings.RollLag = CameraTypes.RollLagDefault;
            input.Settings.CalmBank = CameraTypes.CalmBank(75f);
            return input;
        });
    }

    // ---- Settings ----

    [Fact]
    public void TheDefaultsAreAFifthOfASecondAndTheWholeBank()
    {
        Assert.Equal((0.2f, 0.6f), (CameraTypes.RollLagDefault, CameraTypes.RollLagMax));
        Assert.Equal((100f, 100f), (CameraTypes.BankShareDefault, CameraTypes.BankShareMax));
        Assert.Equal((CameraTypes.RollLagMax, CameraTypes.BankShareMax), (CockpitTags.RollLagMax, CockpitTags.BankShareMax));
    }

    // A hand-edited config file can't take either setting out of its slider's range; NaN is off.
    [Theory]
    [InlineData(0.2f, 0.2f)]
    [InlineData(0f, 0f)]
    [InlineData(0.6f, 0.6f)]
    [InlineData(-1f, 0f)]
    [InlineData(5f, 0.6f)]
    [InlineData(float.NaN, 0f)]
    public void RollLagStaysInRange(float seconds, float expected) => Assert.Equal(expected, CameraTypes.RollLagIn(seconds));

    [Theory]
    [InlineData(75f, 0.25f)]
    [InlineData(100f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(50f, 0.5f)]
    [InlineData(150f, 0f)]
    [InlineData(-20f, 1f)]
    [InlineData(float.NaN, 0f)]
    public void BankShareStaysInRange(float percent, float calm) => Assert.Equal(calm, CameraTypes.CalmBank(percent), 6);

    // The rig keeps its own settings in range too: past the ends is the end, NaN is off.
    [Fact]
    public void TheRigKeepsTheSettingsInRange()
    {
        var name = "barrel roll 90";
        AssertSame(Fly(Flight(name), 0.6f, 0f), FlyRaw(name, 9f, 3f));
        AssertSame(Fly(Flight(name), 0f, 100f), FlyRaw(name, -1f, -2f));
        AssertSame(Fly(Flight(name), 0f, 100f), FlyRaw(name, float.NaN, float.NaN));
    }

    private static TransitionTests.Run FlyRaw(string name, float lag, float calm) =>
        Fly(Flight(name), 0f, 100f, (frame, input) =>
        {
            input.Settings.RollLag = lag;
            input.Settings.CalmBank = calm;
            return input;
        });

    private static void AssertSame(TransitionTests.Run a, TransitionTests.Run b)
    {
        for (var k = 0; k < a.Pictures.Count; k++)
            Assert.Equal(a.Pictures[k], b.Pictures[k]);
    }
}
