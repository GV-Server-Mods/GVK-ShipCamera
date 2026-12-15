using System.Collections.Generic;
using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: the pullback cockpit tag (speed pull-back). Read in any capitals, kept in the
// slider's range, bad values noted; it can only lower the player's own setting (a tag never adds
// motion past the player's choice); the settings button writes it, and a section written before it
// existed still reads and writes cleanly.
public class CockpitTagPullBackTests
{
    private static readonly CameraValues Player = new CameraValues
    {
        Type = CameraType.Plane,
        InvertedView = true,
        NoseUp = 75f,
        NoseDown = 60f,
        ZoomMin = 1.5f,
        ZoomMax = 8f,
        PositionLag = 0f,
        PitchMin = -60f,
        PitchMax = 85f,
        RollLag = CameraTypes.RollLagDefault,
        BankShare = CameraTypes.BankShareDefault,
        PullBack = 50f,
    };

    // The section the button wrote before the pullback key existed.
    private const string OlderSection = "[Rover/Plane Camera]\nprofile=plane\ninverted=on\nnoseup=75\nnosedown=60\nzoom=1.5-8\nlag=0\nlook=-60,85\nrolllag=0.2\nbank=100\n";

    private static CockpitTags.Tags Read(string line) => CockpitTags.Parse("[Rover/Plane Camera]\n" + line);

    [Theory]
    [InlineData("pullback=30", 30f)]
    [InlineData("PullBack=30%", 30f)]
    [InlineData("PULLBACK = 12.5 %", 12.5f)]
    [InlineData("pullback=0", 0f)]
    [InlineData("pullback=50", 50f)]
    [InlineData("pullback=100", 50f)]
    [InlineData("pullback=250", 50f)]
    [InlineData("pullback=-10", 0f)]
    [InlineData("pullback=40 ; calmer", 40f)]
    public void PullBackReads(string line, float expected)
    {
        var tags = Read(line);
        Assert.True(tags.HasPullBack, line);
        Assert.Equal(expected, tags.PullBack);
        Assert.Null(tags.BadKey);
    }

    [Theory]
    [InlineData("pullback=far")]
    [InlineData("pullback=")]
    [InlineData("pullback=%")]
    [InlineData("pullback=NaN")]
    [InlineData("pullback=Infinity")]
    public void BadValuesAreNoted(string line)
    {
        var tags = Read(line);
        Assert.False(tags.HasPullBack);
        Assert.Equal("pullback", tags.BadKey);
        Assert.Equal(Player.PullBack, CockpitTags.Apply(Player, tags, true).PullBack);
    }

    [Theory]
    [InlineData(50f, "pullback=20", 20f)]
    [InlineData(50f, "pullback=0", 0f)]
    [InlineData(50f, "pullback=100", 50f)]
    [InlineData(0f, "pullback=60", 0f)]
    [InlineData(25f, "pullback=40", 25f)]
    [InlineData(50f, "pullback=30%", 30f)]
    public void PullBackIsLoweredNeverRaised(float player, string line, float expected)
    {
        var values = Player;
        values.PullBack = player;
        Assert.Equal(expected, CockpitTags.Apply(values, Read(line), true).PullBack);
        Assert.Equal(player, CockpitTags.Apply(values, Read(line), false).PullBack);
    }

    [Fact]
    public void TheButtonAndTheClipboardWriteIt()
    {
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write("", Player, out var text));
        Assert.EndsWith("rolllag=0.2\nbank=100\npullback=50\n", text);
        Assert.EndsWith("bank=100\r\npullback=50\r\n", CockpitTags.ClipboardText(Player));
    }

    // What it writes reads back as the player's settings, and a second press is the same text.
    [Theory]
    [MemberData(nameof(Values))]
    public void TheRoundTripKeepsIt(float pullBack)
    {
        var values = Player;
        values.PullBack = pullBack;
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write("[Flight Assist]\nStick bank = 80\n", values, out var text));
        var tags = CockpitTags.Parse(text);
        Assert.Equal((true, pullBack), (tags.HasPullBack, tags.PullBack));
        Assert.Equal(values, CockpitTags.Apply(values, tags, true));
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(text, values, out var again));
        Assert.Same(text, again);
    }

    public static IEnumerable<object[]> Values()
    {
        foreach (var value in new[] { 0f, 5f, 25f, 37.5f, 50f })
            yield return new object[] { value };
    }

    // Owner, 2026-12-14: the slider tops out at 50%. A section written when it went to 100 still
    // reads, kept to 50, still lower only; the button writes the player's own (at most 50) number.
    [Fact]
    public void AnOlderHigherNumberReadsAsFifty()
    {
        var older = OlderSection + "pullback=100\n";
        var tags = CockpitTags.Parse(older);
        Assert.Null(tags.BadKey);
        Assert.Equal((true, 50f), (tags.HasPullBack, tags.PullBack));
        Assert.Equal(50f, CockpitTags.Apply(Player, tags, true).PullBack);
        var lower = Player;
        lower.PullBack = 25f;
        Assert.Equal(25f, CockpitTags.Apply(lower, tags, true).PullBack);

        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(older, lower, out var text));
        Assert.Equal(OlderSection + "pullback=25\n", text);
        Assert.EndsWith("pullback=50\r\n", CockpitTags.ClipboardText(Player));
    }

    // A section written before the key existed reads (the player's own pull-back applies) and the
    // button adds the key, stable on a second press.
    [Fact]
    public void AnOlderSectionReadsAndWritesCleanly()
    {
        var tags = CockpitTags.Parse(OlderSection);
        Assert.True(tags.Found);
        Assert.Null(tags.BadKey);
        Assert.False(tags.HasPullBack);
        Assert.Equal(Player.PullBack, CockpitTags.Apply(Player, tags, true).PullBack);

        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(OlderSection, Player, out var text));
        Assert.Equal(OlderSection + "pullback=50\n", text);
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(text, Player, out _));
    }
}
