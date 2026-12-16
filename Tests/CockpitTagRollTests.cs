using System;
using System.Collections.Generic;
using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: the rolllag and bank cockpit tags (plane mode phase 3). Read in any capitals,
// kept in the sliders' range, bad values noted; each can only lower the player's own setting; the
// settings button writes both, and an older section without them still reads and writes cleanly.
public class CockpitTagRollTests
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
    };

    // The section the button wrote before these two keys existed.
    private const string OlderSection = "[Rover/Plane Camera]\nprofile=plane\ninverted=on\nnoseup=75\nnosedown=60\nzoom=1.5-8\nlag=0\nlook=-60,85\n";

    private static CockpitTags.Tags Read(string line) => CockpitTags.Parse("[Rover/Plane Camera]\n" + line);

    [Theory]
    [InlineData("rolllag=0.3", 0.3f)]
    [InlineData("ROLLLAG=0.3", 0.3f)]
    [InlineData("RollLag = 0.15", 0.15f)]
    [InlineData("rolllag=0", 0f)]
    [InlineData("rolllag=0.6", 0.6f)]
    [InlineData("rolllag=2", 0.6f)]
    [InlineData("rolllag=-1", 0f)]
    [InlineData("rolllag=0.25 ; softer", 0.25f)]
    public void RollLagReads(string line, float expected)
    {
        var tags = Read(line);
        Assert.True(tags.HasRollLag);
        Assert.Equal(expected, tags.RollLag);
        Assert.True(tags.Any);
        Assert.Null(tags.BadKey);
    }

    [Theory]
    [InlineData("bank=50", 50f)]
    [InlineData("BANK=50", 50f)]
    [InlineData("Bank = 60%", 60f)]
    [InlineData("bank=0", 0f)]
    [InlineData("bank=100", 100f)]
    [InlineData("bank=150", 100f)]
    [InlineData("bank=-5", 0f)]
    [InlineData("bank=37.5", 37.5f)]
    public void BankReads(string line, float expected)
    {
        var tags = Read(line);
        Assert.True(tags.HasBank);
        Assert.Equal(expected, tags.Bank);
        Assert.True(tags.Any);
        Assert.Null(tags.BadKey);
    }

    // A bad value is skipped and gets the red note, as for every other key.
    [Theory]
    [InlineData("rolllag=soft", "rolllag")]
    [InlineData("rolllag=", "rolllag")]
    [InlineData("RollLag=NaN", "RollLag")]
    [InlineData("bank=half", "bank")]
    [InlineData("bank=%", "bank")]
    [InlineData("Bank=50%%", "Bank")]
    [InlineData("bank=Infinity", "bank")]
    public void BadValuesAreNoted(string line, string key)
    {
        var tags = Read(line);
        Assert.False(tags.HasRollLag);
        Assert.False(tags.HasBank);
        Assert.Equal(key, tags.BadKey);
        Assert.Contains(key, CockpitTags.BadKeyNote(tags.BadKey));
    }

    // Each only lowers the player's own setting, never raises it: a builder can make the camera
    // calmer, never wilder.
    [Theory]
    [InlineData(0.2f, "rolllag=0.1", 0.1f)]
    [InlineData(0.2f, "rolllag=0", 0f)]
    [InlineData(0.2f, "rolllag=0.6", 0.2f)]
    [InlineData(0f, "rolllag=0.4", 0f)]
    [InlineData(0.6f, "rolllag=0.3", 0.3f)]
    public void RollLagIsLoweredNeverRaised(float player, string line, float expected)
    {
        var values = Player;
        values.RollLag = player;
        var applied = CockpitTags.Apply(values, Read(line), true);
        Assert.Equal(expected, applied.RollLag);
        Assert.Equal(values.BankShare, applied.BankShare);
    }

    [Theory]
    [InlineData(75f, "bank=50", 50f)]
    [InlineData(75f, "bank=0", 0f)]
    [InlineData(75f, "bank=100", 75f)]
    [InlineData(0f, "bank=60", 0f)]
    [InlineData(100f, "bank=80", 80f)]
    public void BankIsLoweredNeverRaised(float player, string line, float expected)
    {
        var values = Player;
        values.BankShare = player;
        var applied = CockpitTags.Apply(values, Read(line), true);
        Assert.Equal(expected, applied.BankShare);
        Assert.Equal(values.RollLag, applied.RollLag);
    }

    // Owner, 2026-12-15: the default is half the bank. A player who keeps it gets a lower tag's value,
    // and a higher one (bank=100 from a cockpit saved at the old default) leaves the 50.
    [Theory]
    [InlineData("bank=100", 50f)]
    [InlineData("bank=75", 50f)]
    [InlineData("bank=50", 50f)]
    [InlineData("bank=30", 30f)]
    [InlineData("bank=0", 0f)]
    public void TheDefaultBankShareIsHalfAndATagOnlyLowersIt(string line, float expected)
    {
        Assert.Equal(50f, Player.BankShare);
        Assert.Equal(expected, CockpitTags.Apply(Player, Read(line), true).BankShare);
    }

    // With the switch off, or no section, the player's own two settings.
    [Fact]
    public void OffOrUntaggedIsThePlayers()
    {
        var tags = Read("rolllag=0\nbank=0");
        Assert.Equal(Player, CockpitTags.Apply(Player, tags, false));
        Assert.Equal(Player, CockpitTags.Apply(Player, CockpitTags.Parse("[Script]\nbank=0"), true));
    }

    // ---- The settings button ----

    [Fact]
    public void TheButtonWritesBothKeys()
    {
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write("", Player, out var text));
        Assert.EndsWith("look=-60,85\nrolllag=0.2\nbank=50\npullback=0\n", text);
        var values = Player;
        values.RollLag = 0.45f;
        values.BankShare = 37.5f;
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write("", values, out text));
        Assert.EndsWith("rolllag=0.45\nbank=37.5\npullback=0\n", text);
    }

    [Fact]
    public void TheClipboardHasBothKeys() =>
        Assert.EndsWith("look=-60,85\r\nrolllag=0.2\r\nbank=50\r\npullback=0\r\n", CockpitTags.ClipboardText(Player));

    // What it writes reads back as the player's settings, at the sliders' ends and between.
    [Theory]
    [MemberData(nameof(Rolls))]
    public void TheRoundTripKeepsBoth(float lag, float bank)
    {
        var values = Player;
        values.RollLag = lag;
        values.BankShare = bank;
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write("[Script]\nx=1\n", values, out var text));
        var tags = CockpitTags.Parse(text);
        Assert.Equal((true, lag, true, bank), (tags.HasRollLag, tags.RollLag, tags.HasBank, tags.Bank));
        Assert.Equal(values, CockpitTags.Apply(values, tags, true));

        // A second press is the same text.
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(text, values, out var again));
        Assert.Same(text, again);
    }

    public static IEnumerable<object[]> Rolls()
    {
        foreach (var lag in new[] { 0f, 0.05f, 0.2f, 0.35f, 0.6f })
        {
            foreach (var bank in new[] { 0f, 5f, 50f, 75f, 100f })
                yield return new object[] { lag, bank };
        }
    }

    // A section written before the two keys existed still reads (the player's own roll lag and bank
    // share apply) and the button rewrites it cleanly with them, stable on a second press.
    [Fact]
    public void AnOlderSectionReadsAndWritesCleanly()
    {
        var tags = CockpitTags.Parse(OlderSection);
        Assert.True(tags.Found);
        Assert.Null(tags.BadKey);
        Assert.False(tags.HasRollLag);
        Assert.False(tags.HasBank);
        var applied = CockpitTags.Apply(Player, tags, true);
        Assert.Equal((Player.RollLag, Player.BankShare), (applied.RollLag, applied.BankShare));

        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(OlderSection, Player, out var text));
        Assert.Equal(OlderSection + "rolllag=0.2\nbank=50\npullback=0\n", text);
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(text, Player, out _));
    }

    // Only one of the two keys, by hand: the button adds the other.
    [Fact]
    public void AHandWrittenSectionGetsTheMissingKey()
    {
        var before = OlderSection + "bank=100\n";
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(before, Player, out var text));
        Assert.Equal(OlderSection + "rolllag=0.2\nbank=50\npullback=0\n", text);
    }
}
