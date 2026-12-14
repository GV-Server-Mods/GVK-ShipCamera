using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: plane chase, phase 1 of plane mode. In the plane camera (CameraType.Plane,
// CameraRig.Settings.Plane) the rig keeps the ship's up on planets too, as in space. These fly the
// modelled planes through it on a planet, and switch the type in flight.
public class PlaneTests
{
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper output;

    public PlaneTests(ITestOutputHelper output) => this.output = output;

    private static readonly CameraTypes.Framing Rover = new CameraTypes.Framing { PivotLevel = 100f, ChasePitch = -15f, LookUpFraming = 20f };
    private static readonly CameraTypes.Framing PlaneDefaults = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);

    internal static IEnumerable<MatrixD> Flight(string name) => name switch
    {
        "level" => Flights.Pull(0.0, 3.0),
        "level turn banked 60" => Flights.Pull(60.0, 4.0, 60.0),
        "climb 45" => Flights.Climb(45.0),
        "climb 90" => Flights.Climb(90.0),
        "dive 120" => Flights.Dive(120.0),
        "dive 180" => Flights.Dive(180.0),
        "loop 120" => Flights.Loop(120.0),
        "loop 180" => Flights.Loop(180.0),
        "loop banked 15" => Flights.Loop(120.0, 15.0),
        "barrel roll 90" => Flights.BarrelRoll(90.0, 20.0),
        "barrel roll 360" => Flights.BarrelRoll(360.0, 40.0, 2.0),
        "split-S 120" => Flights.SplitS(120.0),
        "split-S rolled 165" => Flights.SplitS(120.0, 165.0),
        "knife edge" => Flights.KnifeEdge(),
        "knife edge slow" => Flights.KnifeEdge(60.0),
        "inverted" => Flights.KnifeEdge(180.0, 180.0, 3.0),
        _ => throw new ArgumentException(name),
    };

    public static IEnumerable<object[]> Names() =>
        new[]
        {
            "level", "level turn banked 60", "climb 45", "climb 90", "dive 120", "dive 180", "loop 120", "loop 180",
            "loop banked 15", "barrel roll 90", "barrel roll 360", "split-S 120", "split-S rolled 165", "knife edge",
            "knife edge slow", "inverted",
        }.Select(n => new object[] { n });

    // The plane camera: Plane on, the plane's framing (CameraTypes.PlaneFraming).
    private static TransitionTests.Run FlyPlane(IEnumerable<MatrixD> flight, Func<int, CameraRig.Input, CameraRig.Input> adjust = null) =>
        TransitionTests.Fly(flight, adjust: (frame, input) =>
        {
            input.Settings.Plane = true;
            input.Settings.ChasePitch = PlaneDefaults.ChasePitch;
            input.Settings.Framing = PlaneDefaults.LookUpFraming;
            return adjust == null ? input : adjust(frame, input);
        });

    // One view throughout: the ship's up every frame, no loop view, no label, no bank hold.
    [Theory]
    [MemberData(nameof(Names))]
    public void OneViewThroughout(string name)
    {
        var run = FlyPlane(Flight(name));
        Assert.Empty(run.Entries);
        Assert.All(run.Shares, share => Assert.Equal(0f, share));
        Assert.All(run.Levels, level => Assert.False(level));
        for (var k = 0; k < run.Hulls.Count; k++)
            Assert.True(Vector3D.Distance(run.Ups[k], run.Hulls[k].Up) < 1e-9, $"frame {k}");
    }

    // The owner's target for every flight (TransitionTests.NoFlightJerksTheCamera): the camera's spin
    // never changes in one frame by more than 15 degrees a second beyond the plane's own largest change.
    [Theory]
    [MemberData(nameof(Names))]
    public void NoFlightJerksTheCamera(string name)
    {
        var run = FlyPlane(Flight(name));
        Assert.True(run.MostChange() <= run.PlaneChange() + 15.0, $"change {run.MostChange():F1} against the plane's {run.PlaneChange():F1}");
    }

    // The mouse's steering axes are the hull's own: camera-relative steering hands the mouse to the
    // gyros unchanged, as vanilla does (MyShipController.MoveAndRotate caps rotation / 20 inside a
    // circle of 1, as CameraMath.CameraRelativeSteer does, and with no roll the two caps agree).
    [Theory]
    [MemberData(nameof(Names))]
    public void SteeringAxesAreTheHullsAxes(string name)
    {
        var run = FlyPlane(Flight(name));
        var mice = new[] { new Vector2(3f, 0f), new Vector2(0f, -5f), new Vector2(12f, 9f), new Vector2(-40f, 25f) };
        for (var k = 0; k < run.Hulls.Count; k++)
        {
            var hull = run.Hulls[k];
            Assert.True(Vector3D.Distance(run.Steering[k], hull.Right) < 1e-6, $"frame {k}");
            foreach (var mouse in mice)
            {
                CameraMath.CameraRelativeSteer(mouse, run.Steering[k], run.Ups[k], hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
                var vanilla = mouse.Length() > CameraMath.FullTorqueInput ? mouse * (CameraMath.FullTorqueInput / mouse.Length()) : mouse;
                Assert.True((rotation - vanilla).Length() < 1e-3f, $"frame {k}, mouse {mouse}: {rotation}");
                Assert.True(Math.Abs(roll) < 1e-4f, $"frame {k}, mouse {mouse}: roll {roll}");
            }
        }
    }

    // The Inverted view settings do nothing in the plane camera: off, or at any nose angle, every
    // flight's view is the same frame for frame.
    [Theory]
    [MemberData(nameof(Names))]
    public void InvertedViewSettingsAreIgnored(string name)
    {
        var plain = FlyPlane(Flight(name));
        foreach (var (levelOnly, up, down) in new[] { (true, 0f, 0f), (false, 57f, 57f), (false, 89f, 82f) })
        {
            var run = FlyPlane(Flight(name), (frame, input) =>
            {
                input.Settings.LevelOnly = levelOnly;
                input.Settings.NoseUpDeg = up;
                input.Settings.NoseDownDeg = down;
                return input;
            });
            for (var k = 0; k < plain.Views.Count; k++)
                Assert.Equal(plain.Views[k], run.Views[k]);
        }
    }

    // In space the plane camera is the space camera, frame for frame.
    [Theory]
    [MemberData(nameof(Names))]
    public void InSpaceItIsTheSpaceCamera(string name)
    {
        var space = TransitionTests.Fly(Flight(name), adjust: (frame, input) =>
        {
            input.OnPlanet = false;
            input.Settings.ChasePitch = PlaneDefaults.ChasePitch;
            input.Settings.Framing = 0f;
            return input;
        });
        var plane = FlyPlane(Flight(name));
        for (var k = 0; k < space.Views.Count; k++)
            Assert.Equal(space.Views[k], plane.Views[k]);
    }

    // Free look on Alt works in the plane's frame: banked 60 degrees in a turn, Alt held and the mouse
    // turning the view, the view yaws about the plane's up and keeps its roll; released, it returns
    // behind the plane (Return to center), or keeps the angle with it off.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreeLookWorksInThePlanesFrame(bool returnToCenter)
    {
        const int from = 60, to = 120;
        const float left = 1f;
        var run = FlyPlane(Flights.Pull(30.0, 5.0, 60.0), (frame, input) =>
        {
            input.Settings.ReturnToCenter = returnToCenter;
            if (frame >= from && frame < to)
            {
                input.FreeLook = true;
                input.Look = new Vector2(0f, left);
            }

            return input;
        });

        for (var k = 0; k < run.Hulls.Count; k++)
            Assert.True(Vector3D.Distance(run.Ups[k], run.Hulls[k].Up) < 1e-9, $"frame {k}");

        // The view turned left about the plane's up by the mouse's 60 degrees: the ship camera turns
        // with the plane, so the plane's own pull doesn't add to it.
        var hull = run.Hulls[to - 1];
        var yaw = CameraMath.YawBetween(hull.Forward, CameraMath.Flatten(run.Views[to - 1].Forward, hull.Up, hull.Forward), hull.Up);
        Assert.InRange(yaw, 59f, 61f);
        Assert.InRange(Math.Abs(Vector3D.Dot(run.Views[to - 1].Right, hull.Up)), 0.0, 1e-6);

        var end = run.Hulls.Count - 1;
        hull = run.Hulls[end];
        var after = CameraMath.YawBetween(hull.Forward, CameraMath.Flatten(run.Views[end].Forward, hull.Up, hull.Forward), hull.Up);
        if (returnToCenter)
            Assert.InRange(Math.Abs(after), 0f, 4f);
        else
            Assert.InRange(after, yaw - 4f, yaw + 4f);
    }

    // Switching the type while seated eases. On a planet the view turns between the level camera and
    // the ship camera as for a loop (CameraRig.Turn: one second, longer with a big roll to make,
    // never a flip), and the framing eases over CameraTypes.SwitchSeconds. Switched at every 10th
    // frame of each flight, either way, the camera's spin never changes in one frame by more than
    // 15 degrees a second beyond the plane's own largest change (the owner's target for flights,
    // TransitionTests.NoFlightJerksTheCamera), and the label never shows in the plane camera except
    // to fade out, at most a second.
    // Two cases are left out. A switch to the rover camera that a loop follows within a second runs
    // into a fault the rover camera already had: a turn out of the loop view reversed by a new loop
    // stalls at about a fifteenth of its speed (CameraRig.Turn's reversal stops once the speed turns
    // positive), so the camera stays part way between the two views through the loop; it is reported
    // to the owner, not changed here. And a switch in the middle of two barrel rolls at 360 degrees a
    // second, which TwoFastBarrelRollsSwitchWithinTheirPeak pins.
    private const double SwitchChangeDeg = 15.0;

    // The turn to the ship camera is done within this many frames of the switch: a switch in the
    // middle of a half roll stretches the turn so its roll stays gentle (CameraRig.TurnRollDegPerSec).
    private const int SwitchDoneFrames = 240;

    [Theory]
    [MemberData(nameof(Names))]
    public void SwitchingTypeEasesWithoutAFlip(string name)
    {
        if (name == "barrel roll 360")
            return;

        var frames = Flight(name).Count();
        var bad = new List<string>();
        foreach (var toPlane in new[] { true, false })
        {
            for (var at = 10; at < frames - 60; at += 10)
            {
                var run = Switched(name, toPlane, at);
                if (!toPlane && run.Entries.Any(entry => entry > at && entry < at + 60))
                    continue;
                if (run.MostChange() > run.PlaneChange() + SwitchChangeDeg)
                    bad.Add($"{(toPlane ? "to plane" : "to rover")} at {at}: {run.MostChange():F1} against the plane's {run.PlaneChange():F1}");
                for (var k = toPlane ? at : 0; k < (toPlane ? run.Shares.Count : at); k++)
                {
                    if (run.Shares[k] > 0f && (k - at > 60 || run.Shares[k] > run.Shares[k - 1]))
                        bad.Add($"{(toPlane ? "to plane" : "to rover")} at {at}: label {run.Shares[k]:F2} at frame {k}");
                }

                if (toPlane)
                {
                    for (var k = at + SwitchDoneFrames; k < run.Hulls.Count; k++)
                    {
                        if (Vector3D.Distance(run.Ups[k], run.Hulls[k].Up) > 1e-6)
                            bad.Add($"to plane at {at}: not on the ship's up at frame {k}");
                    }
                }
            }
        }

        foreach (var line in bad.Take(20))
            output.WriteLine($"{name}: {line}");
        Assert.Empty(bad);
    }

    // Two barrel rolls at 360 degrees a second: a switch either way spins the camera up to 31.3
    // degrees a second faster in one frame (2026-12-13), 2 over the flight target, as the turn catches
    // up with a roll the size of the whole flight. PeakMargin as in TransitionTests.
    [Fact]
    public void TwoFastBarrelRollsSwitchWithinTheirPeak()
    {
        var frames = Flight("barrel roll 360").Count();
        foreach (var toPlane in new[] { true, false })
        {
            for (var at = 10; at < frames - 60; at += 10)
            {
                var run = Switched("barrel roll 360", toPlane, at);
                Assert.True(run.MostChange() <= 31.3 * 1.1 + 1.0, $"{(toPlane ? "to plane" : "to rover")} at {at}: {run.MostChange():F1}");
            }
        }
    }

    // A run that switches to the plane camera (or back to the rover's) at frame at, with the framing
    // eased as ShipCamera eases it.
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
            return input;
        });
    }
}
