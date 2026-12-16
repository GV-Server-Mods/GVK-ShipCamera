using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-15: a cockpit whose Custom Data has a [Flight Assist] section (WW2-WitM Flight
// Assist 1.4) steers by the picture whatever the steering setting (FlightAssist.SteersByPicture).
public class FlightAssistSectionTests
{
    private const string Ours = "[Rover/Plane Camera]\nprofile=plane\nbank=50\n";

    [Theory]
    [InlineData("[Flight Assist]\n")]
    [InlineData("[Flight Assist]")]
    [InlineData("[flight assist]\r\nPitch rate at full mouse (deg per s)=100\r\n")]
    [InlineData("  [Flight Assist]  \n")]
    [InlineData(Ours + "\n[Flight Assist]\nMouse aim: re-center key=X\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false)=true\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false) = ON\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false)=maybe\n")]
    [InlineData("[Flight Assist]\n; Mouse aim (true/false)=false\n")]
    [InlineData("[Flight Assist]\n[Other]\nMouse aim (true/false)=false\n")]
    [InlineData("[Flight Assist]\n---\nMouse aim (true/false)=false\n")]
    public void ASectionWithMouseAimSteersByThePicture(string customData) =>
        Assert.True(FlightAssist.SteersByPicture(customData));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(Ours)]
    [InlineData("[Flight Assist Extra]\n")]
    [InlineData("Flight Assist\n")]
    [InlineData("x=[Flight Assist]\n")]
    [InlineData("---\n[Flight Assist]\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false)=false\n")]
    [InlineData("[Flight Assist]\r\nmouse aim (TRUE/FALSE) = Off\r\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false)=0\n")]
    [InlineData("[Flight Assist]\nMouse aim (true/false)=no\n")]
    public void NoSectionOrMouseAimOffLeavesTheSetting(string customData) =>
        Assert.False(FlightAssist.SteersByPicture(customData));

    // Live: an edit stores a new string, which is read again; the same string isn't.
    [Fact]
    public void TheReaderFollowsEdits()
    {
        var reader = new FlightAssistReader();
        var plain = Ours;
        Assert.False(reader.Read(1, plain));
        Assert.False(reader.Read(1, plain));

        var added = plain + "\n[Flight Assist]\n";
        Assert.True(reader.Read(1, added));

        var off = added + "Mouse aim (true/false)=false\n";
        Assert.False(reader.Read(1, off));

        Assert.True(reader.Read(1, added));
        Assert.False(reader.Read(2, plain));
        Assert.False(reader.Read(2, null));
    }

    // Only the first CockpitTags.TextLimit characters are read, as for our own section.
    [Fact]
    public void ASectionPastTheTextLimitIsNotRead()
    {
        var filler = new string('x', CockpitTags.TextLimit) + "\n";
        Assert.False(FlightAssist.SteersByPicture(filler + "[Flight Assist]\n"));
        Assert.True(FlightAssist.SteersByPicture("[Flight Assist]\n" + filler));
    }

    // A world unload clears the reader; the next read starts afresh.
    [Fact]
    public void ClearingTheReaderForgetsTheText()
    {
        var reader = new FlightAssistReader();
        var text = "[Flight Assist]\n";
        Assert.True(reader.Read(1, text));
        reader.Clear();
        Assert.False(reader.Read(1, Ours));
        Assert.True(reader.Read(1, text));
    }

    // The section is only read: saving our own section leaves [Flight Assist] byte for byte, and the
    // cockpit still steers by the picture afterwards.
    [Fact]
    public void SavingOurSectionLeavesTheFlightAssistSection()
    {
        const string flightAssist = "[Flight Assist]\r\nPitch rate at full mouse (deg per s)=100\r\nMouse aim: dead zone (share of the full-rate angle, 0-0.5)=0.1\r\n";
        var values = new CameraValues
        {
            Type = CameraType.Plane, InvertedView = true, NoseUp = 75f, NoseDown = 60f, ZoomMin = 1.5f, ZoomMax = 8f,
            PositionLag = 0f, PitchMin = -60f, PitchMax = 85f, RollLag = 0.2f, BankShare = CameraTypes.BankShareDefault,
        };
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(flightAssist, values, out var text));
        Assert.StartsWith(flightAssist, text);
        Assert.True(FlightAssist.SteersByPicture(text));
    }
}
