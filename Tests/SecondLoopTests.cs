using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: a loop view that starts again while the camera is still turning out of the last
// one (a second loop flown straight after the first, or a pull-up or dive steepened again) stalled:
// the turn's speed stopped turning round once it crossed zero, so it crawled on at about a fifteenth
// of its speed, the view stayed part blended through the loop, the mouse's steering axes flipped and
// a banked loop jerked 121 in one frame. These fly those cases at every pair of look limits.
public class SecondLoopTests
{
    private static double Angle(Vector3D a, Vector3D b) =>
        MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1.0, 1.0)));

    // Each starts the loop view a second time while the turn out of the first is under way.
    private static IEnumerable<MatrixD> Flight(string name) => name switch
    {
        "two loops 180" => Flights.Segments(0.0, (180, 0, 4.0), (0, 0, 2.5)),
        "two loops 180 banked 15" => Flights.Segments(15.0, (180, 0, 4.0), (0, 0, 2.5)),
        "climb, ease, climb" => Flights.Segments(0.0, (90, 0, 1.0), (0, 0, 0.5), (-90, 0, 0.3), (0, 0, 0.3), (90, 0, 0.3), (0, 0, 0.5), (-90, 0, 0.95), (0, 0, 2.5)),
        "dive, ease, dive" => Flights.Segments(0.0, (-90, 0, 0.85), (0, 0, 0.3), (90, 0, 0.3), (0, 0, 0.3), (-90, 0, 0.4), (0, 0, 0.3), (90, 0, 0.95), (0, 0, 2.5)),
        "loop, then a dive" => Flights.Segments(0.0, (180, 0, 1.9), (-180, 0, 0.6), (0, 0, 0.2), (180, 0, 0.45), (0, 0, 2.5)),
        _ => throw new ArgumentException(name),
    };

    private static readonly string[] Names = { "two loops 180", "two loops 180 banked 15", "climb, ease, climb", "dive, ease, dive", "loop, then a dive" };

    public static IEnumerable<object[]> Cases() =>
        from name in Names
        from limits in new[] { (-60f, 85f), (-30f, 85f), (-20f, 85f), (-60f, 45f), (-60f, 20f), (-20f, 20f) }
        select new object[] { name, limits.Item1, limits.Item2 };

    // The turn round runs smoothly through zero and on to the loop view within about a turn's time;
    // the turn out of the second loop ends too. Every limit holds: one-frame change 25, the mouse's
    // axes 3.5 degrees a frame beyond the plane's own turn, the turn out 1.7 times the plane's speed.
    [Theory]
    [MemberData(nameof(Cases))]
    public void ASecondLoopViewTurnsInFully(string name, float min, float max)
    {
        var run = TransitionTests.Fly(Flight(name), min, max);
        Assert.Equal(2, run.Entries.Count);
        Assert.Equal(2, run.Exits.Count);
        var again = run.Entries[1];
        Assert.True(run.Shares[again] > 0f, "the second loop view starts during the turn out");
        var full = run.Shares.FindIndex(again, share => share >= 1f);
        Assert.InRange(full - again, 1, 62);
        var low = Enumerable.Range(again, full - again).OrderBy(k => run.Shares[k]).First();
        Assert.InRange(low - again, 0, 10);
        for (var k = low + 1; k <= full; k++)
            Assert.True(run.Shares[k] >= run.Shares[k - 1], $"frame {k}: the share fell");
        Assert.Equal(0f, run.Shares[run.Shares.Count - 1]);

        Assert.InRange(run.MostChange(), 0.0, 25.0);
        for (var k = 2; k < run.Hulls.Count; k++)
            Assert.True(Angle(run.Steering[k - 1], run.Steering[k]) - run.HullSpin(k).Length() / 60.0 <= 3.5, $"frame {k}: the mouse's axes jumped");
        foreach (var exit in run.Exits)
            Assert.InRange(run.MostSpeed(exit, exit + 70) / run.MostPlaneSpeed(exit, exit + 70), 0.0, 1.7);
    }

    // Leaving the first loop view and starting the second never moves the plane on screen faster in a
    // frame than the steady flight before it does, or than 0.25 degrees, whichever is more.
    [Theory]
    [InlineData("two loops 180", 35f)]
    [InlineData("two loops 180 banked 15", 0f)]
    [InlineData("two loops 180 banked 15", 35f)]
    [InlineData("climb, ease, climb", 35f)]
    [InlineData("dive, ease, dive", 35f)]
    [InlineData("loop, then a dive", 35f)]
    public void ASecondLoopViewKeepsThePlacementTarget(string name, float framing)
    {
        var steps = PlacementTests.Fly(Flight(name), framing);
        Assert.InRange(steps.Degrees[2], 0.0, Math.Max(steps.Degrees[0], 0.25) + 0.02);
    }
}
