using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: bank share and flight assist scripts (WW2WitM FlightAssist: gyro override, the
// mouse read as a stick in the plane's own axes, a turn request banks the plane toward "Stick bank at
// full turn", 80 degrees by default, at TurnRoll x RollRate = 36 degrees a second, and the wings level
// when the stick is let go). With the default Camera-relative steering (On Unless Gyro Override) the
// plugin steps aside while the script flies, so the mouse turns the plane about its own axes, which
// match the picture only at bank share 100% and roll lag 0. These measure how far the picture and the
// controls part, and check the script's [Flight Assist] section and ours share a Custom Data.
public class FlightAssistTests
{
    private const float Dt = 1f / 60f;
    // The script's defaults: degrees a second it rolls into a turn and back to level.
    private const double RollIn = 0.6 * 60.0;
    private const double LevelGain = 0.7 * 60.0;

    private readonly ITestOutputHelper output;

    public FlightAssistTests(ITestOutputHelper output) => this.output = output;

    // A turn request held for a while, then let go: the script rolls into bank, the plane turns
    // (15 degrees a second at 60 of bank, scaled by the bank), then the wings level.
    internal static IEnumerable<MatrixD> AssistedTurn(double bank, double holdSeconds = 3.0)
    {
        double rolled = 0.0, heading = 0.0;
        for (var i = 0; i < 60 * (holdSeconds + 6.0); i++)
        {
            var t = i * Dt;
            var turning = t < bank / RollIn + holdSeconds;
            rolled = turning ? Math.Min(bank, rolled + RollIn * Dt) : Math.Max(0.0, rolled - LevelGain * Math.Min(1.0, rolled / 90.0) * Dt);
            heading += 15.0 * Math.Tan(MathHelper.ToRadians(rolled)) / Math.Tan(MathHelper.ToRadians(60.0)) * Dt;
            var banked = MatrixD.CreateRotationZ(MathHelper.ToRadians(rolled));
            yield return banked * MatrixD.CreateRotationY(MathHelper.ToRadians(-heading));
        }
    }

    private static double OffUp(MatrixD picture, MatrixD hull, Vector3D axis)
    {
        var motion = Vector3D.Cross(axis, hull.Forward);
        var side = Vector3D.Dot(motion, picture.Right);
        var up = Vector3D.Dot(motion, picture.Up);
        return MathHelper.ToDegrees(Math.Atan2(side * Math.Sign(up), Math.Abs(up)));
    }

    private static double OffSide(MatrixD picture, MatrixD hull, Vector3D axis)
    {
        var motion = Vector3D.Cross(axis, hull.Forward);
        var side = Vector3D.Dot(motion, picture.Right);
        var up = Vector3D.Dot(motion, picture.Up);
        return MathHelper.ToDegrees(Math.Atan2(up * Math.Sign(side), Math.Abs(side)));
    }

    // Steering stepped aside (the plane's own axes): how far a pull-up and a turn request lean on
    // screen, most during the roll-in and steady in the turn, at each bank share and roll lag.
    [Fact]
    public void WithTheScriptFlyingTheControlsMatchThePictureOnlyAtTheWholeBank()
    {
        output.WriteLine("bank  share  lag  | pull-up lean: most, steady | turn lean: most, steady");
        foreach (var bank in new[] { 40.0, 80.0 })
        {
            foreach (var share in new[] { 100f, 75f, 50f, 0f })
            {
                foreach (var lag in new[] { 0f, 0.2f })
                {
                    var run = RollTests.Fly(AssistedTurn(bank), lag, share);
                    var steady = (int)((bank / RollIn + 2.5) * 60.0);
                    double mostPull = 0.0, mostTurn = 0.0;
                    for (var k = 0; k < run.Hulls.Count; k++)
                    {
                        mostPull = Math.Max(mostPull, Math.Abs(OffUp(run.Pictures[k], run.Hulls[k], run.Hulls[k].Right)));
                        mostTurn = Math.Max(mostTurn, Math.Abs(OffSide(run.Pictures[k], run.Hulls[k], run.Hulls[k].Up)));
                    }

                    var pull = Math.Abs(OffUp(run.Pictures[steady], run.Hulls[steady], run.Hulls[steady].Right));
                    var turn = Math.Abs(OffSide(run.Pictures[steady], run.Hulls[steady], run.Hulls[steady].Up));
                    output.WriteLine($"{bank,4:F0}  {share,5:F0}  {lag,3:F1}  | {mostPull,6:F1} {pull,6:F1}         | {mostTurn,6:F1} {turn,6:F1}");

                    if (share == 100f && lag == 0f)
                        Assert.InRange(mostPull, 0.0, 1e-6);
                    if (share == 0f)
                        Assert.True(pull > bank * 0.8, $"{bank}: {pull:F1}");
                }
            }
        }
    }

    // Camera-relative steering forced on (Always On) while the script flies: the plugin turns a pure
    // screen pull-up into the plane's axes before the script reads them (MyShipController keeps the
    // changed RotationIndicator, which the script reads). Below the whole bank the script then reads
    // part of it as a turn request out of the bank (the raised wing's side), which it answers by
    // rolling the wings back toward level or past it. The plugin adds no roll.
    [Fact]
    public void ForcedOnTheScriptReadsAScreenPullUpAsPartTurn()
    {
        output.WriteLine("bank  share | what the script reads for a pure screen pull-up: pitch, yaw (share of it), roll");
        foreach (var bank in new[] { 40.0, 80.0 })
        {
            foreach (var share in new[] { 100f, 75f, 50f, 0f })
            {
                var run = RollTests.Fly(AssistedTurn(bank), 0f, share);
                var k = (int)((bank / RollIn + 2.5) * 60.0);
                var hull = run.Hulls[k];
                CameraMath.CameraRelativeSteer(new Vector2(-10f, 0f), run.Steering[k], run.SteerUps[k], hull.Right, hull.Up, hull.Backward, out var rotation, out var roll);
                var yawShare = Math.Abs(rotation.Y) / rotation.Length();
                output.WriteLine($"{bank,4:F0}  {share,5:F0} | {rotation.X,6:F2} {rotation.Y,6:F2} ({yawShare * 100.0,4:F0}%) {roll,8:E1}");
                if (share == 100f)
                    Assert.InRange(yawShare, 0.0, 1e-3);
                else
                {
                    Assert.True(yawShare > 0.1, $"{bank} {share}: {yawShare:F3}");
                    // The plane banks left (its right wing up): the turn read is to the right, out of it.
                    Assert.True(hull.Right.Y > 0.0 && rotation.Y > 0f, $"{bank} {share}: {rotation}");
                }
            }
        }
    }

    // ---- The script's section beside ours ----

    // The section as FlightAssistPlane.cs reads it (AssistSettings.Build), with its own key names.
    private const string AssistSection =
        "[Flight Assist]\n"
        + "Pitch rate at full mouse (deg per s)=60\n"
        + "Roll into turns (0-1, negative reverses)=0.6\n"
        + "Mouse as virtual stick (true/false)=true\n"
        + "Virtual stick: bank at full turn (degrees)=80\n"
        + "Return to level (0-1)=0.7\n"
        + "Max nose angle from flight path (degrees)=25\n";

    private static readonly CameraValues Player = new CameraValues
    {
        Type = CameraType.Plane, InvertedView = true, NoseUp = 75f, NoseDown = 60f, ZoomMin = 1.5f, ZoomMax = 8f,
        PositionLag = 0f, PitchMin = -60f, PitchMax = 85f, RollLag = 0f, BankShare = 100f, PullBack = 25f,
    };

    // Ours before, after, or written into a Custom Data holding only the script's section: our reader
    // finds only ours, the button leaves the script's lines as they were, and the script's own parser
    // (MyIni, as FlightAssistSession.ReadSettings calls it) still reads every one of its values.
    [Theory]
    [InlineData("")]
    [InlineData("before")]
    [InlineData("after")]
    public void TheScriptsSectionIsLeftAlone(string where)
    {
        var ours = "[Rover/Plane Camera]\nprofile=plane\nbank=50\n";
        var text = where == "before" ? ours + "\n" + AssistSection : where == "after" ? AssistSection + "\n" + ours : AssistSection;

        var tags = CockpitTags.Parse(text);
        Assert.Equal(where != "", tags.Found);
        Assert.Null(tags.BadKey);

        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(text, Player, out var written));
        Assert.Contains(AssistSection, written);
        Assert.Equal(Player, CockpitTags.Apply(Player, CockpitTags.Parse(written), true));
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(written, Player, out _));

        var ini = new MyIni();
        Assert.True(ini.TryParse(written));
        Assert.True(ini.ContainsSection("Flight Assist"));
        Assert.Equal(80f, ini.Get("Flight Assist", "Virtual stick: bank at full turn (degrees)").ToSingle(0f));
        Assert.True(ini.Get("Flight Assist", "Mouse as virtual stick (true/false)").ToBoolean(false));
        Assert.Equal(25f, ini.Get("Flight Assist", "Max nose angle from flight path (degrees)").ToSingle(0f));
        Assert.Equal("plane", ini.Get("Rover/Plane Camera", "profile").ToString());
    }
}
