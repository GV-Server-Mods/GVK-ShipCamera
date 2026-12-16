using System;
using System.Collections.Generic;
using System.Linq;
using ClientPlugin;
using VRageMath;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-13: per-cockpit camera profiles from the cockpit's Custom Data (CockpitTags). These
// pin the tag format, the precedence the owner chose (the switch, controls never changed, tags over the
// player's camera settings, lag only lowered, the player's settings for the rest), the clamping to the
// sliders' ranges, the seat's fallback to the flying cockpit, the notes, and a live profile switch in
// flight.
public class CockpitTagsTests
{
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper output;

    public CockpitTagsTests(ITestOutputHelper output) => this.output = output;

    // The player's settings at the plugin's defaults.
    private static readonly CameraValues Player = new CameraValues
    {
        Type = CameraType.Rover,
        InvertedView = true,
        NoseUp = 75f,
        NoseDown = 60f,
        ZoomMin = 1.5f,
        ZoomMax = 8f,
        PositionLag = 0f,
        PitchMin = -60f,
        PitchMax = 85f,
        RollLag = 0.2f,
        BankShare = 100f,
    };

    private const string Example = "[ShipCamera]\r\nprofile=plane\r\ninverted=off\r\nnoseup=70\r\nnosedown=65\r\nzoom=2-6\r\nlag=0.1\r\nlook=-45,80\r\n";

    private static string Lines(params string[] lines) => string.Join("\n", lines);

    // ---- The format ----

    [Fact]
    public void TheExampleSetsEveryKey()
    {
        var tags = CockpitTags.Parse(Example);
        Assert.True(tags.Found);
        Assert.Null(tags.BadKey);
        Assert.True(tags.HasType && tags.Type == CameraType.Plane);
        Assert.True(tags.HasInverted && !tags.Inverted);
        Assert.True(tags.HasNoseUp && tags.NoseUp == 70f);
        Assert.True(tags.HasNoseDown && tags.NoseDown == 65f);
        Assert.True(tags.HasZoom && tags.ZoomMin == 2f && tags.ZoomMax == 6f);
        Assert.True(tags.HasLag && tags.Lag == 0.1f);
        Assert.True(tags.HasLook && tags.LookDown == -45f && tags.LookUp == 80f);
    }

    [Theory]
    [InlineData("[ShipCamera]")]
    [InlineData("[RoverCamera]")]
    [InlineData("[shipcamera]")]
    [InlineData("[ROVERCAMERA]")]
    [InlineData("  [ ShipCamera ]  ")]
    public void BothSectionNamesInAnyCase(string header)
    {
        var tags = CockpitTags.Parse(header + "\nprofile=plane");
        Assert.True(tags.Found);
        Assert.Equal(CameraType.Plane, tags.Type);
    }

    [Theory]
    [InlineData("PROFILE = Plane", CameraType.Plane)]
    [InlineData("  profile=rover  ", CameraType.Rover)]
    [InlineData("profile=plane ; for the jets", CameraType.Plane)]
    [InlineData("profile=plane # for the jets", CameraType.Plane)]
    public void KeysAndWordsInAnyCaseWithComments(string line, CameraType expected)
    {
        var tags = CockpitTags.Parse("[ShipCamera]\n" + line);
        Assert.True(tags.HasType);
        Assert.Equal(expected, tags.Type);
        Assert.Null(tags.BadKey);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("yes", true)]
    [InlineData("no", false)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("OFF", false)]
    public void InvertedTakesOnOrOff(string value, bool expected)
    {
        var tags = CockpitTags.Parse("[ShipCamera]\ninverted=" + value);
        Assert.True(tags.HasInverted);
        Assert.Equal(expected, tags.Inverted);
    }

    // Programmable block scripts write their own sections in the same Custom Data: only ours is read,
    // keys of the same name elsewhere are left alone, and our section ends at the next one or at "---".
    [Fact]
    public void CoexistsWithOtherSections()
    {
        var text = Lines(
            "[Flight Assist]",
            "profile=rover",
            "lag=1",
            "",
            "[ShipCamera]",
            "; plane settings for this fighter",
            "profile=plane",
            "",
            "[Script]",
            "zoom=1-2",
            "lag=0.5");
        var tags = CockpitTags.Parse(text);
        Assert.True(tags.Found);
        Assert.Equal(CameraType.Plane, tags.Type);
        Assert.False(tags.HasZoom);
        Assert.False(tags.HasLag);
        Assert.Null(tags.BadKey);

        var free = CockpitTags.Parse(Lines("[ShipCamera]", "profile=plane", "---", "lag=0.5", "free text = anything"));
        Assert.Equal(CameraType.Plane, free.Type);
        Assert.False(free.HasLag);
        Assert.Null(free.BadKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("profile=plane")]
    [InlineData("[Script]\nprofile=plane")]
    [InlineData("[ShipCameras]\nprofile=plane")]
    [InlineData("[ShipCamera\nprofile=plane")]
    public void NoSectionNoTags(string text)
    {
        var tags = CockpitTags.Parse(text);
        Assert.False(tags.Found);
        Assert.False(tags.Any);
        Assert.Null(tags.BadKey);
    }

    // Only the first section counts; a second one is another section and ends the first.
    [Fact]
    public void TheFirstSectionCounts()
    {
        var tags = CockpitTags.Parse(Lines("[RoverCamera]", "profile=rover", "[ShipCamera]", "profile=plane", "lag=0.2"));
        Assert.Equal(CameraType.Rover, tags.Type);
        Assert.False(tags.HasLag);
    }

    // The parser stops at the game's limit of 64,000 characters, so a section past it is never read.
    [Fact]
    public void TextPastTheGamesLimitIsNotRead()
    {
        var filler = new string('x', CockpitTags.TextLimit - 10) + "\n";
        Assert.False(CockpitTags.Parse(filler + "[ShipCamera]\nprofile=plane").Found);
        var near = new string('x', CockpitTags.TextLimit - 40) + "\n[ShipCamera]\nprofile=plane\n";
        Assert.True(CockpitTags.Parse(near).HasType);
    }

    // ---- Bad keys and values ----

    // Unknown keys and bad values are skipped, the rest still read; the first one is named for the note.
    [Theory]
    [InlineData("speed=2", "speed")]
    [InlineData("profile=jet", "profile")]
    [InlineData("profile=", "profile")]
    [InlineData("inverted=maybe", "inverted")]
    [InlineData("noseup=steep", "noseup")]
    [InlineData("noseup=NaN", "noseup")]
    [InlineData("nosedown=Infinity", "nosedown")]
    [InlineData("noseup=70,5", "noseup")]
    [InlineData("zoom=3", "zoom")]
    [InlineData("zoom=6-2", "zoom")]
    [InlineData("zoom=2-", "zoom")]
    [InlineData("zoom=a-b", "zoom")]
    [InlineData("lag=slow", "lag")]
    [InlineData("look=-60", "look")]
    [InlineData("look=down,up", "look")]
    [InlineData("just words", "just words")]
    [InlineData("=plane", "=")]
    public void BadKeysAreSkippedAndNamed(string line, string key)
    {
        var tags = CockpitTags.Parse(Lines("[ShipCamera]", line, "profile=plane"));
        Assert.Equal(key, tags.BadKey);
        Assert.Equal(CameraType.Plane, tags.Type);
        var applied = CockpitTags.Apply(Player, tags, true);
        var only = Player;
        only.Type = CameraType.Plane;
        Assert.Equal(only, applied);
    }

    [Fact]
    public void TheFirstBadKeyIsNamedCutShort()
    {
        var tags = CockpitTags.Parse(Lines("[ShipCamera]", "first=1", "second=2"));
        Assert.Equal("first", tags.BadKey);
        var longKey = CockpitTags.Parse(Lines("[ShipCamera]", new string('k', 100) + "=1"));
        Assert.Equal(24, longKey.BadKey.Length);
    }

    // ---- Clamping to the sliders' ranges ----

    [Theory]
    [InlineData("noseup=10", 57f)]
    [InlineData("noseup=95", 89f)]
    [InlineData("noseup=70.5", 70.5f)]
    public void NoseUpIsClamped(string line, float expected) =>
        Assert.Equal(expected, CockpitTags.Parse("[ShipCamera]\n" + line).NoseUp);

    [Theory]
    [InlineData("nosedown=10", 57f)]
    [InlineData("nosedown=89", 82f)]
    [InlineData("nosedown=-70", 57f)]
    public void NoseDownIsClamped(string line, float expected) =>
        Assert.Equal(expected, CockpitTags.Parse("[ShipCamera]\n" + line).NoseDown);

    [Theory]
    [InlineData("zoom=0.1-50", 0.5f, 20f)]
    [InlineData("zoom=1.5-6", 1.5f, 6f)]
    [InlineData("zoom=1-1", 1f, 2f)]
    [InlineData("zoom=10-12", 5f, 12f)]
    [InlineData("zoom = 2 - 3", 2f, 3f)]
    public void ZoomIsClamped(string line, float min, float max)
    {
        var tags = CockpitTags.Parse("[ShipCamera]\n" + line);
        Assert.True(tags.HasZoom);
        Assert.Equal(min, tags.ZoomMin);
        Assert.Equal(max, tags.ZoomMax);
        Assert.True(tags.ZoomMin <= tags.ZoomMax);
    }

    [Theory]
    [InlineData("lag=-1", 0f)]
    [InlineData("lag=5", 1f)]
    [InlineData("lag=0.25", 0.25f)]
    public void LagIsClamped(string line, float expected) =>
        Assert.Equal(expected, CockpitTags.Parse("[ShipCamera]\n" + line).Lag);

    [Theory]
    [InlineData("look=-120,120", -89f, 89f)]
    [InlineData("look=20,-20", 0f, 0f)]
    [InlineData("look=-30, 60", -30f, 60f)]
    public void LookIsClamped(string line, float down, float up)
    {
        var tags = CockpitTags.Parse("[ShipCamera]\n" + line);
        Assert.Equal(down, tags.LookDown);
        Assert.Equal(up, tags.LookUp);
    }

    // The tag ranges are the sliders' ranges (Config's sliders use the same numbers).
    [Fact]
    public void TheRangesAreTheSliders()
    {
        Assert.Equal((0.5f, 5f, 2f, 20f), (CockpitTags.ZoomMinLow, CockpitTags.ZoomMinHigh, CockpitTags.ZoomMaxLow, CockpitTags.ZoomMaxHigh));
        Assert.Equal((1f, -89f, 89f), (CockpitTags.LagMax, CockpitTags.LookDownLow, CockpitTags.LookUpHigh));
        Assert.Equal((57.0, 89.0, 82.0), (CameraMath.ManeuverOverTopMinDeg, CameraMath.ManeuverNoseUpMaxDeg, CameraMath.ManeuverNoseDownMaxDeg));
    }

    // ---- Precedence ----

    private static IEnumerable<CameraValues> Players()
    {
        yield return Player;
        yield return new CameraValues { Type = CameraType.Plane, InvertedView = false, NoseUp = 57f, NoseDown = 82f, ZoomMin = 0.5f, ZoomMax = 20f, PositionLag = 0.4f, PitchMin = -89f, PitchMax = 0f, RollLag = 0f, BankShare = 100f };
        yield return new CameraValues { Type = CameraType.Rover, InvertedView = true, NoseUp = 89f, NoseDown = 57f, ZoomMin = 5f, ZoomMax = 2f, PositionLag = 1f, PitchMin = 0f, PitchMax = 89f, RollLag = 0.6f, BankShare = 0f };
    }

    // Rule 5 and the "no tags" promise: with no section (or an empty one) the player's settings come
    // back exactly, so an untagged cockpit is today's camera.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[Script]\nprofile=plane\nlag=1")]
    [InlineData("[ShipCamera]")]
    [InlineData("[ShipCamera]\nspeed=9")]
    public void NoTagsIsThePlayersSettings(string text)
    {
        var tags = CockpitTags.Parse(text);
        foreach (var player in Players())
        {
            Assert.Equal(player, CockpitTags.Apply(player, tags, true));
            Assert.Equal(player, CockpitTags.Apply(player, tags, false));
        }
    }

    // Rule 1: the switch off ignores tags entirely.
    [Fact]
    public void TheSwitchOffIgnoresTags()
    {
        var tags = CockpitTags.Parse(Example);
        foreach (var player in Players())
            Assert.Equal(player, CockpitTags.Apply(player, tags, false));
    }

    // Rule 3: each tag sets its camera setting; rule 5: every other one stays the player's.
    [Theory]
    [InlineData("profile=plane")]
    [InlineData("inverted=off")]
    [InlineData("noseup=70")]
    [InlineData("nosedown=65")]
    [InlineData("zoom=2-6")]
    [InlineData("look=-45,80")]
    public void EachTagSetsOnlyItsSetting(string line)
    {
        var tags = CockpitTags.Parse("[ShipCamera]\n" + line);
        var expected = Player;
        switch (line.Split('=')[0])
        {
            case "profile": expected.Type = CameraType.Plane; break;
            case "inverted": expected.InvertedView = false; break;
            case "noseup": expected.NoseUp = 70f; break;
            case "nosedown": expected.NoseDown = 65f; break;
            case "zoom": expected.ZoomMin = 2f; expected.ZoomMax = 6f; break;
            case "look": expected.PitchMin = -45f; expected.PitchMax = 80f; break;
        }

        Assert.Equal(expected, CockpitTags.Apply(Player, tags, true));
    }

    [Fact]
    public void TheWholeExampleOverTheDefaults()
    {
        var applied = CockpitTags.Apply(Player, CockpitTags.Parse(Example), true);
        Assert.Equal(new CameraValues
        {
            Type = CameraType.Plane, InvertedView = false, NoseUp = 70f, NoseDown = 65f, ZoomMin = 2f, ZoomMax = 6f,
            PositionLag = 0f, PitchMin = -45f, PitchMax = 80f, RollLag = 0.2f, BankShare = 100f,
        }, applied);
    }

    // Rule 4: a tag may lower Position lag, never raise it past the player's own setting.
    [Theory]
    [InlineData(0.3f, "lag=0.1", 0.1f)]
    [InlineData(0.3f, "lag=0", 0f)]
    [InlineData(0.3f, "lag=0.5", 0.3f)]
    [InlineData(0.3f, "lag=1", 0.3f)]
    [InlineData(0f, "lag=0.5", 0f)]
    [InlineData(1f, "lag=0.2", 0.2f)]
    [InlineData(0.3f, "lag=0.3", 0.3f)]
    public void LagIsLoweredNeverRaised(float playerLag, string line, float expected)
    {
        var player = Player;
        player.PositionLag = playerLag;
        Assert.Equal(expected, CockpitTags.Apply(player, CockpitTags.Parse("[ShipCamera]\n" + line), true).PositionLag);
    }

    // Rule 2: the player's controls are never in the tags' reach. They aren't camera values at all,
    // and their names are unknown keys.
    [Fact]
    public void ControlsAreNeverChanged()
    {
        var fields = typeof(CameraValues).GetFields().Select(f => f.Name).ToArray();
        Assert.Equal(new[] { "Type", "InvertedView", "NoseUp", "NoseDown", "ZoomMin", "ZoomMax", "PositionLag", "PitchMin", "PitchMax", "RollLag", "BankShare", "PullBack" }, fields);

        foreach (var line in new[] { "steering=gyro", "steering=off", "mode=vanilla", "mousemode=camera", "vanilla=on", "key=/", "cameraRelativeSteering=false", "enabled=off" })
        {
            var tags = CockpitTags.Parse("[ShipCamera]\n" + line);
            Assert.False(tags.Any, line);
            Assert.NotNull(tags.BadKey);
        }
    }

    // ---- Which cockpit's tags ----

    // The seat's own section wins, even an empty one; a seat without one uses the flying cockpit's.
    [Fact]
    public void ASeatWithoutTagsUsesTheFlyingCockpits()
    {
        var plane = CockpitTags.Parse("[ShipCamera]\nprofile=plane");
        var seat = CockpitTags.Parse("[ShipCamera]\nprofile=rover");
        var empty = CockpitTags.Parse("[ShipCamera]");
        var none = CockpitTags.Parse("[Script]\nx=1");

        Assert.Equal(CameraType.Plane, CockpitTags.Choose(none, true, plane).Type);
        Assert.Equal(CameraType.Rover, CockpitTags.Choose(seat, true, plane).Type);
        Assert.False(CockpitTags.Choose(empty, true, plane).Any);
        // No other cockpit flies the grid (or the seat is the one flying it): the seat's, which is none.
        Assert.False(CockpitTags.Choose(none, false, plane).Found);
        Assert.Equal(Player, CockpitTags.Apply(Player, CockpitTags.Choose(none, false, plane), true));
    }

    // ---- Reading ----

    // A poll of unchanged text reparses nothing and allocates nothing; a new string (the game stores a
    // new one on every edit) or another block reparses.
    [Fact]
    public void PollsReparseOnlyNewText()
    {
        var reader = new TagReader();
        var text = new string(Example.ToCharArray());
        Assert.True(reader.Read(7, text));
        Assert.False(reader.Read(7, text));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var changed = false;
        for (var k = 0; k < 10000; k++)
            changed |= reader.Read(7, text);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.False(changed);

        Assert.True(reader.Read(7, new string(Example.ToCharArray())));
        Assert.True(reader.Read(8, reader.Text));
        Assert.True(reader.Read(8, "[ShipCamera]\nprofile=rover"));
        Assert.Equal(CameraType.Rover, reader.Tags.Type);

        reader.Clear();
        Assert.False(reader.Tags.Found);
        Assert.True(reader.Read(8, string.Empty));
    }

    // One bad-key note per cockpit and text: polls and re-sitting don't repeat it; an edit does.
    [Fact]
    public void OneBadKeyNotePerCockpitAndText()
    {
        var notes = new BadKeyNotes();
        var text = "[ShipCamera]\nspeed=2";
        Assert.True(notes.ShouldWarn(1, text));
        Assert.False(notes.ShouldWarn(1, text));
        Assert.True(notes.ShouldWarn(2, text));
        Assert.False(notes.ShouldWarn(2, text));
        Assert.True(notes.ShouldWarn(1, new string(text.ToCharArray())));
        notes.Clear();
        Assert.True(notes.ShouldWarn(1, text));
    }

    // The profile note shows on sitting, and when a live edit adds tags, changes the profile or moves
    // the tags to another cockpit; never for an untagged cockpit or an edit of other values.
    [Fact]
    public void TheProfileNote()
    {
        var none = default(CockpitTags.Tags);
        var plane = CockpitTags.Parse("[ShipCamera]\nprofile=plane\nzoom=2-6");
        var planeWider = CockpitTags.Parse("[ShipCamera]\nprofile=plane\nzoom=2-10");
        var rover = CockpitTags.Parse("[ShipCamera]\nprofile=rover\nzoom=2-6");
        var lagOnly = CockpitTags.Parse("[ShipCamera]\nlag=0.1");

        Assert.True(CockpitTags.ShowNote(none, false, plane, false, true));
        Assert.True(CockpitTags.ShowNote(plane, false, plane, false, true));
        Assert.False(CockpitTags.ShowNote(none, false, none, false, true));
        Assert.False(CockpitTags.ShowNote(plane, false, plane, false, false));
        Assert.False(CockpitTags.ShowNote(plane, false, planeWider, false, false));
        Assert.True(CockpitTags.ShowNote(plane, false, rover, false, false));
        Assert.True(CockpitTags.ShowNote(none, false, lagOnly, false, false));
        Assert.True(CockpitTags.ShowNote(plane, false, plane, true, false));
        Assert.False(CockpitTags.ShowNote(plane, false, none, false, false));

        Assert.Equal("Rover Camera: plane profile (cockpit)", CockpitTags.Note(plane, false));
        Assert.Equal("Rover Camera: rover profile (main cockpit)", CockpitTags.Note(rover, true));
        Assert.Equal("Rover Camera: camera tags (cockpit)", CockpitTags.Note(lagOnly, false));
        Assert.Equal("Rover Camera: cockpit tag \"speed\" not understood, ignored", CockpitTags.BadKeyNote("speed"));
    }

    // ---- A live edit in flight ----

    private static readonly CameraTypes.Framing RoverFraming = new CameraTypes.Framing { PivotLevel = 100f, ChasePitch = -15f, LookUpFraming = 20f };
    private static readonly CameraTypes.Framing PlaneFraming = CameraTypes.PlaneFraming(CameraTypes.PlanePivotDefault, CameraTypes.PlaneChaseDefault);

    private const string RoverTag = "[ShipCamera]\nprofile=rover";
    private const string PlaneTag = "[ShipCamera]\nprofile=plane";

    // A flight in a cockpit whose tags are edited at frame at (by the player or a programmable
    // block), read as ShipCamera reads them: on sitting (frame 0) and every 60 frames, the camera type
    // from CockpitTags.Apply eased as ShipCamera eases it. applied gets the frame the switch took.
    private static TransitionTests.Run Edited(string name, string before, string after, int at, out int applied)
    {
        var reader = new TagReader();
        var share = 0f;
        var was = (bool?)null;
        var switched = -1;
        var run = TransitionTests.Fly(PlaneTests.Flight(name), adjust: (frame, input) =>
        {
            if (frame % 60 == 0)
                reader.Read(1, frame >= at ? after : before);
            var values = CockpitTags.Apply(Player, reader.Tags, true);
            var plane = CameraTypes.Known(values.Type) == CameraType.Plane;
            if (was.HasValue && was != plane && switched < 0)
                switched = frame;
            was = plane;
            share = CameraTypes.StepShare(share, plane, Dt, input.Fresh);
            var framing = CameraTypes.Mix(RoverFraming, PlaneFraming, share);
            input.Settings.Plane = plane;
            input.Settings.ChasePitch = framing.ChasePitch;
            input.Settings.Framing = framing.LookUpFraming;
            input.Settings.FramingBlend = 30f;
            input.Settings.PitchMin = values.PitchMin;
            input.Settings.PitchMax = values.PitchMax;
            input.Settings.NoseUpDeg = values.NoseUp;
            input.Settings.NoseDownDeg = values.NoseDown;
            return input;
        });
        applied = switched;
        return run;
    }

    // Switching the profile by a live edit keeps one smooth view, exactly as switching Camera type
    // in the settings does (PlaneTests.SwitchingTypeEasesWithoutAFlip, same limits): the camera's spin
    // never changes in one frame by more than 15 degrees a second beyond the plane's own largest
    // change, the label never shows in the plane camera except to fade out, and the edit takes effect
    // within a second. Two barrel rolls at 360 degrees a second are left out there too.
    [Theory]
    [MemberData(nameof(PlaneTests.Names), MemberType = typeof(PlaneTests))]
    public void ALiveProfileEditKeepsOneSmoothView(string name)
    {
        if (name == "barrel roll 360")
            return;

        var frames = PlaneTests.Flight(name).Count();
        var bad = new List<string>();
        foreach (var toPlane in new[] { true, false })
        {
            for (var at = 15; at < frames - 120; at += 15)
            {
                var run = Edited(name, toPlane ? RoverTag : PlaneTag, toPlane ? PlaneTag : RoverTag, at, out var applied);
                var where = $"{(toPlane ? "to plane" : "to rover")} edited at {at}";
                if (applied < at || applied - at > 60)
                    bad.Add($"{where}: applied at {applied}");
                if (run.MostChange() > run.PlaneChange() + 15.0)
                    bad.Add($"{where}: {run.MostChange():F1} against the plane's {run.PlaneChange():F1}");
                for (var k = toPlane ? applied : 1; k < (toPlane ? run.Shares.Count : applied); k++)
                {
                    if (run.Shares[k] > 0f && (k - applied > 60 || run.Shares[k] > run.Shares[k - 1]))
                        bad.Add($"{where}: label {run.Shares[k]:F2} at frame {k}");
                }
            }
        }

        foreach (var line in bad.Take(20))
            output.WriteLine($"{name}: {line}");
        Assert.Empty(bad);
    }

    // Sitting in a cockpit tagged plane starts on the plane camera at once, with no turn from the rover's.
    [Fact]
    public void SittingInAPlaneTaggedCockpitStartsInThePlaneCamera()
    {
        var run = Edited("loop 120", PlaneTag, PlaneTag, 0, out _);
        for (var k = 0; k < run.Hulls.Count; k++)
            Assert.True(Vector3D.Distance(run.Ups[k], run.Hulls[k].Up) < 1e-6, $"frame {k}");
        Assert.All(run.Shares, s => Assert.Equal(0f, s));
    }
}
