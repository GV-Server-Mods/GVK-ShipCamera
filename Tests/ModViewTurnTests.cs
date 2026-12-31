using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// A view turn a mod asks for without Alt (ModViewTurn), as WW2-WitM Flight Assist's Free look only
// does: free look on Alt treats it as Alt held, and camera-relative steering pauses.
public class ModViewTurnTests
{
    private const float Dt = 1f / 60f;
    // One unit of rotation input turns the view this many degrees at mouse sensitivity 1.
    private const float DegreesPerUnit = 0.13f;
    private const int Start = 60;
    private const int Stop = 118;
    private const float Step = -30f;

    // The mouse moving slowly right to left: a turn every third frame from Start to Stop, 20 in all.
    private static Vector2 SlowSweep(int frame) =>
        frame >= Start && frame < Stop && (frame - Start) % 3 == 0 ? new Vector2(0f, Step) : Vector2.Zero;

    private static readonly int Turns = Enumerable.Range(0, Stop).Count(f => SlowSweep(f) != Vector2.Zero);
    private static readonly int LastTurn = Enumerable.Range(0, Stop).Last(f => SlowSweep(f) != Vector2.Zero);
    private static readonly float Swept = -Turns * Step * DegreesPerUnit;

    // Heading north, level, yawing at degrees a second.
    private static IEnumerable<MatrixD> Flight(double yawRate = 0.0, int frames = 420) =>
        Enumerable.Range(0, frames).Select(k => MatrixD.CreateRotationY(MathHelper.ToRadians(yawRate * k * Dt)));

    // Flies the camera as ShipCamera does in free look on Alt with no Alt held: each frame's mod turn
    // goes through ModViewTurn, and free look is MouseModes.FreeLook's.
    private static TransitionTests.Run Fly(IEnumerable<MatrixD> flight, Func<int, Vector2> modTurn,
        bool returnToCenter = true, List<bool> steers = null)
    {
        var view = new ModViewTurn();
        return TransitionTests.Fly(flight, adjust: (frame, input) =>
        {
            var turn = view.Turn(modTurn(frame), false, frame);
            var active = view.Active(frame);
            input.FreeLook = MouseModes.FreeLook(MouseMode.FreeLookOnAlt, false, active);
            input.Look = -turn * DegreesPerUnit;
            input.Settings.ReturnToCenter = returnToCenter;
            steers?.Add(MouseModes.SteersRelativeToCamera(true, CameraSteering.AlwaysOn, false, active));
            return input;
        });
    }

    // Degrees the view is turned from the hull's heading.
    private static double Off(TransitionTests.Run run, int frame) =>
        Math.Abs(CameraMath.YawBetween(CameraMath.Flatten(run.Hulls[frame].Forward, Vector3D.Up, Vector3D.Forward),
            CameraMath.Flatten(run.Views[frame].Forward, Vector3D.Up, Vector3D.Forward), Vector3D.Up));

    [Fact]
    public void ModTurnLooksAroundAndHoldsThroughGaps()
    {
        var run = Fly(Flight(), SlowSweep);
        Assert.InRange(Off(run, Start - 1), 0.0, 0.01);
        Assert.InRange(Off(run, LastTurn), Swept - 0.1, Swept + 0.1);
        // The chase never pulls back between turns or during the hold.
        for (var k = Start + 1; k <= LastTurn + ModViewTurn.HoldFrames; k++)
            Assert.True(Off(run, k) >= Off(run, k - 1) - 1e-3, $"pulled back at frame {k}");
        Assert.InRange(Off(run, LastTurn + ModViewTurn.HoldFrames), Swept - 0.1, Swept + 0.1);
    }

    [Fact]
    public void ViewSwingsBackAfterTheModStops()
    {
        var run = Fly(Flight(), SlowSweep);
        Assert.True(Off(run, LastTurn + ModViewTurn.HoldFrames + 2) < Swept - 0.1, "not swinging back");
        Assert.InRange(Off(run, run.Views.Count - 1), 0.0, 1.0);
    }

    [Fact]
    public void ReturnToCenterOffKeepsTheAngle()
    {
        var run = Fly(Flight(), SlowSweep, returnToCenter: false);
        Assert.InRange(Off(run, run.Views.Count - 1), Swept - 0.5, Swept + 0.5);
    }

    // The camera keeps following the plane's turns: after a look it ends where it would have without one.
    [Fact]
    public void ViewFollowsTheTurningPlaneAfterTheLook()
    {
        var looked = Fly(Flight(20.0), SlowSweep);
        var still = Fly(Flight(20.0), _ => Vector2.Zero);
        var last = looked.Views.Count - 1;
        Assert.InRange(Math.Abs(Off(looked, last) - Off(still, last)), 0.0, 1.0);
        Assert.InRange(Off(looked, last), 0.0, 30.0);
    }

    [Fact]
    public void SteeringPausesWhileTheModTurnsTheView()
    {
        var steers = new List<bool>();
        Fly(Flight(), SlowSweep, steers: steers);
        for (var k = 0; k < steers.Count; k++)
            Assert.True(steers[k] == (k < Start || k > LastTurn + ModViewTurn.HoldFrames), $"frame {k}: {steers[k]}");
    }

    // Alt's own turns, a seat without ship control, and a turn of nothing are not a mod's.
    [Theory]
    [InlineData(3f, -2f, true)]
    [InlineData(0f, 0f, false)]
    public void GamesOwnAndEmptyTurnsChangeNothing(float x, float y, bool gamesOwn)
    {
        var view = new ModViewTurn();
        view.Steered(Vector2.One, new Vector2(x, y));
        Assert.Equal(new Vector2(x, y), view.Turn(new Vector2(x, y), gamesOwn, 10));
        Assert.False(view.Active(10));
    }

    [Fact]
    public void FirstModTurnGetsTheInputFromBeforeSteering()
    {
        var view = new ModViewTurn();
        view.Steered(new Vector2(1f, 2f), new Vector2(-2f, 1f));
        Assert.Equal(new Vector2(1f, 2f), view.Turn(new Vector2(-2f, 1f), false, 10));
        // Used once: the same turn next frame is taken as it comes.
        Assert.Equal(new Vector2(-2f, 1f), view.Turn(new Vector2(-2f, 1f), false, 11));
    }

    [Fact]
    public void OtherModTurnsPassAsTheyCome()
    {
        var view = new ModViewTurn();
        view.Steered(new Vector2(1f, 2f), new Vector2(-2f, 1f));
        Assert.Equal(new Vector2(5f, 5f), view.Turn(new Vector2(5f, 5f), false, 10));
    }

    [Fact]
    public void HoldRunsOutAfterHalfASecond()
    {
        var view = new ModViewTurn();
        Assert.False(view.Active(0));
        view.Turn(Vector2.One, false, 100);
        Assert.True(view.Active(100 + ModViewTurn.HoldFrames));
        Assert.False(view.Active(101 + ModViewTurn.HoldFrames));
    }

    // Without a mod turn, both modes look and steer as before.
    [Theory]
    [InlineData(MouseMode.FreeLookOnAlt, false, false)]
    [InlineData(MouseMode.FreeLookOnAlt, true, true)]
    [InlineData(MouseMode.MouseOnCamera, false, true)]
    [InlineData(MouseMode.MouseOnCamera, true, true)]
    public void FreeLookWithoutAModTurnIsUnchanged(MouseMode mode, bool alt, bool freeLook) =>
        Assert.Equal(freeLook, MouseModes.FreeLook(mode, alt, false));

    [Fact]
    public void MouseOnCameraLooksTheSameWithAModTurn()
    {
        Assert.True(MouseModes.FreeLook(MouseMode.MouseOnCamera, false, true));
        var view = new ModViewTurn();
        // Mouse on camera records no steering, so a mod's turn (the arrow keys) is taken as it comes.
        view.Steered(Vector2.Zero, Vector2.Zero);
        Assert.Equal(new Vector2(0f, 9f), view.Turn(new Vector2(0f, 9f), false, 10));
    }
}
