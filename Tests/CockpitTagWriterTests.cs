using System;
using System.Collections.Generic;
using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: the "Save to this cockpit" button (until 2026-12-15 "Save my settings to this cockpit") (CockpitTags.Write). These pin that
// it replaces only our section, keeps every other byte and the text's line endings, writes what the
// parser reads back, is stable on a second press, never writes past the game's limit, and that the
// tags it writes change nothing on screen for the player who wrote them.
public class CockpitTagWriterTests
{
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

    private static readonly CameraValues Plane = new CameraValues
    {
        Type = CameraType.Plane,
        InvertedView = false,
        NoseUp = 70f,
        NoseDown = 65f,
        ZoomMin = 2f,
        ZoomMax = 6f,
        PositionLag = 0.3f,
        PitchMin = -45f,
        PitchMax = 80f,
        RollLag = 0.45f,
        BankShare = 40f,
    };

    private const string DefaultsBody = "profile=rover\ninverted=on\nnoseup=75\nnosedown=60\nzoom=1.5-8\nlag=0\nlook=-60,85\nrolllag=0.2\nbank=100\npullback=0\n";

    private static string Written(string current, CameraValues values)
    {
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(current, values, out var text));
        return text;
    }

    // Each setting at its slider's ends and in between, and the plugin's defaults.
    public static IEnumerable<object[]> Players()
    {
        yield return new object[] { Player };
        yield return new object[] { Plane };
        yield return new object[]
        {
            new CameraValues { Type = CameraType.Plane, InvertedView = true, NoseUp = 57f, NoseDown = 57f, ZoomMin = 0.5f, ZoomMax = 2f, PositionLag = 0f, PitchMin = -89f, PitchMax = 0f, RollLag = 0f, BankShare = 100f },
        };
        yield return new object[]
        {
            new CameraValues { Type = CameraType.Rover, InvertedView = false, NoseUp = 89f, NoseDown = 82f, ZoomMin = 5f, ZoomMax = 20f, PositionLag = 1f, PitchMin = 0f, PitchMax = 89f, RollLag = 0.6f, BankShare = 0f },
        };
        yield return new object[]
        {
            new CameraValues { Type = CameraType.Rover, InvertedView = true, NoseUp = 61f, NoseDown = 77f, ZoomMin = 1.7f, ZoomMax = 13.5f, PositionLag = 0.37f, PitchMin = -33f, PitchMax = 41f, RollLag = 0.35f, BankShare = 55f },
        };
    }

    // ---- What it writes ----

    [Fact]
    public void EmptyCustomDataGetsTheSectionAlone()
    {
        Assert.Equal("[Rover/Plane Camera]\n" + DefaultsBody, Written("", Player));
        Assert.Equal("[Rover/Plane Camera]\n" + DefaultsBody, Written(null, Player));
    }

    // Write, then parse: the parser reads back every value the player has.
    [Theory]
    [MemberData(nameof(Players))]
    public void TheParserReadsBackTheSameValues(CameraValues player)
    {
        var tags = CockpitTags.Parse(Written("", player));
        Assert.True(tags.Found);
        Assert.Null(tags.BadKey);
        Assert.True(tags.HasType && tags.HasInverted && tags.HasNoseUp && tags.HasNoseDown && tags.HasZoom && tags.HasLag && tags.HasLook);
        Assert.Equal(player.Type, tags.Type);
        Assert.Equal(player.InvertedView, tags.Inverted);
        Assert.Equal(player.NoseUp, tags.NoseUp);
        Assert.Equal(player.NoseDown, tags.NoseDown);
        Assert.Equal(player.ZoomMin, tags.ZoomMin);
        Assert.Equal(player.ZoomMax, tags.ZoomMax);
        Assert.Equal(player.PositionLag, tags.Lag);
        Assert.Equal(player.PitchMin, tags.LookDown);
        Assert.Equal(player.PitchMax, tags.LookUp);
    }

    // After the press the cockpit's tags apply on the next poll. They are the player's own settings,
    // so the camera's settings are exactly what they were: nothing on screen moves.
    [Theory]
    [MemberData(nameof(Players))]
    public void TheWrittenTagsChangeNothingForTheWriter(CameraValues player)
    {
        Assert.Equal(player, CockpitTags.Apply(player, CockpitTags.Parse(Written("", player)), true));
        Assert.Equal(player, CockpitTags.Apply(player, CockpitTags.Parse(Written("[Script]\nx=1\n", player)), true));
    }

    // The sliders allow a closest zoom past the farthest; the parser doesn't, so the closest is written
    // no farther than the farthest.
    [Fact]
    public void AZoomTheWrongWayRoundIsWrittenInOrder()
    {
        var player = Player;
        player.ZoomMin = 5f;
        player.ZoomMax = 2f;
        var tags = CockpitTags.Parse(Written("", player));
        Assert.Null(tags.BadKey);
        Assert.Equal(2f, tags.ZoomMin);
        Assert.Equal(2f, tags.ZoomMax);
    }

    // ---- Keeping other data safe ----

    [Fact]
    public void ReplacesOnlyOurSectionBetweenOthers()
    {
        var before = "[Flight Assist]\nmode=hover\n\n[ShipCamera]\nprofile=plane\nlag=1\n\n[Script]\nzoom=1-2\n";
        Assert.Equal("[Flight Assist]\nmode=hover\n\n[ShipCamera]\n" + DefaultsBody + "\n[Script]\nzoom=1-2\n", Written(before, Player));
    }

    [Fact]
    public void KeepsTheHeaderTheBlockUses()
    {
        Assert.Equal("[RoverCamera]\n" + DefaultsBody, Written("[RoverCamera]\nprofile=plane\n", Player));
        Assert.Equal("x\n  [ roverCAMERA ]  \n" + DefaultsBody + "[Other]\n", Written("x\n  [ roverCAMERA ]  \nprofile=plane\n[Other]\n", Player));
    }

    [Fact]
    public void AppendsAfterOtherSectionsAndFreeText()
    {
        Assert.Equal("[Script]\nx=1\n\n[Rover/Plane Camera]\n" + DefaultsBody, Written("[Script]\nx=1", Player));
        Assert.Equal("[Script]\nx=1\n\n[Rover/Plane Camera]\n" + DefaultsBody, Written("[Script]\nx=1\n", Player));
        Assert.Equal("[Script]\nx=1\n\n[Rover/Plane Camera]\n" + DefaultsBody, Written("[Script]\nx=1\n\n", Player));
        Assert.Equal("Just a note about this ship.\n\n[Rover/Plane Camera]\n" + DefaultsBody, Written("Just a note about this ship.", Player));
    }

    // MyIni's free text starts at a "---" line: a new section goes before it, and the free text stays.
    [Fact]
    public void ANewSectionGoesBeforeTheFreeText()
    {
        var before = "[Script]\nx=1\n---\nfree text\n";
        Assert.Equal("[Script]\nx=1\n\n[Rover/Plane Camera]\n" + DefaultsBody + "\n---\nfree text\n", Written(before, Player));
        // A section of ours already in the free text is the one the plugin reads, so it is the one replaced.
        var inFree = "[Script]\nx=1\n---\nfree text\n[ShipCamera]\nprofile=plane\n";
        Assert.Equal("[Script]\nx=1\n---\nfree text\n[ShipCamera]\n" + DefaultsBody, Written(inFree, Player));
        Assert.Equal("[Rover/Plane Camera]\n" + DefaultsBody + "\n---\nfree\n", Written("---\nfree\n", Player));
    }

    // Our section ends at a "---" line, which stays with what follows it.
    [Fact]
    public void AnExistingSectionEndsAtTheFreeText()
    {
        var before = "[ShipCamera]\nprofile=plane\n---\nfree text\n";
        Assert.Equal("[ShipCamera]\n" + DefaultsBody + "---\nfree text\n", Written(before, Player));
    }

    // The text's own line endings are kept: CRLF text gets CRLF lines, LF text LF.
    [Fact]
    public void KeepsTheTextsLineEndings()
    {
        var crlf = Written("[Script]\r\nx=1\r\n", Player);
        Assert.Equal("[Script]\r\nx=1\r\n\r\n[Rover/Plane Camera]\r\n" + DefaultsBody.Replace("\n", "\r\n"), crlf);
        var replaced = Written("[Script]\r\nx=1\r\n\r\n[ShipCamera]\r\nprofile=plane\r\n\r\n[End]\r\n", Player);
        Assert.Equal("[Script]\r\nx=1\r\n\r\n[ShipCamera]\r\n" + DefaultsBody.Replace("\n", "\r\n") + "\r\n[End]\r\n", replaced);
        Assert.DoesNotContain("\r\n", Written("[Script]\nx=1\n", Player));
    }

    // Every byte outside our section is the same before and after.
    [Theory]
    [InlineData("[A]\na=1\n\n[ShipCamera]\nprofile=plane\n\n[B]\nb=2\n---\nfree", "[A]\na=1\n\n", "\n[B]\nb=2\n---\nfree")]
    [InlineData("intro  \r\n[ShipCamera]\r\nlag=0.2\r\n\r\n\r\n[B]", "intro  \r\n", "\r\n\r\n[B]")]
    public void OtherBytesAreUntouched(string before, string head, string tail)
    {
        var after = Written(before, Plane);
        Assert.StartsWith(head, after);
        Assert.EndsWith(tail, after);
    }

    // ---- Pressing twice, and leaving equal text alone ----

    [Theory]
    [InlineData("")]
    [InlineData("[Script]\nx=1")]
    [InlineData("[Script]\r\nx=1\r\n")]
    [InlineData("[A]\na=1\n\n[ShipCamera]\nprofile=plane\n\n[B]\nb=2\n")]
    [InlineData("[RoverCamera]\nprofile=plane")]
    [InlineData("---\nfree")]
    [InlineData("free text only")]
    public void PressingTwiceGivesTheSameText(string before)
    {
        var once = Written(before, Plane);
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(once, Plane, out var twice));
        Assert.Same(once, twice);
        // Other settings then the first again: the same text as the first press.
        Assert.Equal(once, Written(Written(once, Player), Plane));
    }

    // A section that already reads as the player's settings is left alone, however it is laid out.
    [Fact]
    public void EqualSettingsLeaveTheTextAlone()
    {
        var mine = "[ShipCamera] \n; my rover\nLAG = 0\nprofile=Rover\ninverted=1\nnoseup=75.0\nnosedown=60\nzoom = 1.5 - 8\nlook=-60, 85\nRollLag=0.20\nBANK = 100%\nPullBack=0%\n";
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(mine, Player, out var text));
        Assert.Same(mine, text);
    }

    // A section with a key not understood is rewritten, even if its values match.
    [Fact]
    public void ABadKeyIsRewritten()
    {
        var before = "[ShipCamera]\n" + DefaultsBody + "speed=2\n";
        Assert.Equal("[ShipCamera]\n" + DefaultsBody, Written(before, Player));
    }

    // ---- The clipboard ----

    // Not seated (or the write refused), the button copies the section alone: the same section the
    // writer puts in empty Custom Data, with Windows line breaks, and it parses back to the same values.
    [Theory]
    [MemberData(nameof(Players))]
    public void TheClipboardHoldsTheSameSection(CameraValues player)
    {
        var copied = CockpitTags.ClipboardText(player);
        Assert.Equal(Written("", player).Replace("\n", "\r\n"), copied);
        Assert.Equal(Written("", player), copied.Replace("\r\n", "\n"));
        Assert.Equal(player, CockpitTags.Apply(player, CockpitTags.Parse(copied), true));
        Assert.Equal(player, CockpitTags.Apply(player, CockpitTags.Parse(copied.Replace("\r\n", "\n")), true));
    }

    // ---- The game's limit ----

    [Fact]
    public void NeverWritesPastTheGamesLimit()
    {
        var full = new string('x', CockpitTags.TextLimit);
        Assert.Equal(CockpitTags.WriteResult.TooLong, CockpitTags.Write(full, Player, out var text));
        Assert.Same(full, text);
        var over = new string('x', CockpitTags.TextLimit + 1);
        Assert.Equal(CockpitTags.WriteResult.TooLong, CockpitTags.Write(over, Player, out text));
        Assert.Same(over, text);

        // Room for the section: written, and at most the limit.
        var section = Written("", Player);
        var room = new string('x', CockpitTags.TextLimit - section.Length - 2);
        var fits = Written(room, Player);
        Assert.Equal(CockpitTags.TextLimit, fits.Length);
        Assert.Equal(CockpitTags.WriteResult.TooLong, CockpitTags.Write(room + "x", Player, out _));

        // A section near the limit is replaced in place when the result still fits.
        var tail = new string('y', CockpitTags.TextLimit - section.Length - 30);
        var near = "[ShipCamera]\nlag=1\n[Tail]\n" + tail;
        Assert.True(near.Length <= CockpitTags.TextLimit);
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(near, Player, out var replaced));
        Assert.EndsWith(tail, replaced);
    }

    // Review of PR #10, finding 1: the button writes only when the terminal would let the player change
    // the block. A passenger seat on another faction's grid is refused and the settings go to the
    // clipboard, whatever the Custom Data holds.
    [Theory]
    [InlineData(false, false, CockpitTags.WriteResult.Unchanged, CockpitTags.SaveOutcome.CopyNotSeated)]
    [InlineData(true, false, CockpitTags.WriteResult.Unchanged, CockpitTags.SaveOutcome.CopyRefused)]
    [InlineData(true, false, CockpitTags.WriteResult.Written, CockpitTags.SaveOutcome.CopyRefused)]
    [InlineData(true, false, CockpitTags.WriteResult.TooLong, CockpitTags.SaveOutcome.CopyRefused)]
    [InlineData(true, true, CockpitTags.WriteResult.TooLong, CockpitTags.SaveOutcome.CopyTooLong)]
    [InlineData(true, true, CockpitTags.WriteResult.Written, CockpitTags.SaveOutcome.Write)]
    [InlineData(true, true, CockpitTags.WriteResult.Unchanged, CockpitTags.SaveOutcome.AlreadySaved)]
    public void WritesOnlyWhereThePlayerMayChangeTheBlock(bool seated, bool mayChange, CockpitTags.WriteResult result, CockpitTags.SaveOutcome outcome) =>
        Assert.Equal(outcome, CockpitTags.Save(seated, mayChange, result));
}
