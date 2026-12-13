using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

public class MouseModeTests
{
    [Theory]
    [InlineData(MouseMode.FreeLookOnAlt, MouseMode.MouseOnCamera)]
    [InlineData(MouseMode.MouseOnCamera, MouseMode.Vanilla)]
    [InlineData(MouseMode.Vanilla, MouseMode.FreeLookOnAlt)]
    public void PilotCyclesEveryMode(MouseMode saved, MouseMode expected) =>
        Assert.Equal(expected, MouseModes.Next(saved, flying: true));

    [Theory]
    [InlineData(MouseMode.FreeLookOnAlt, MouseMode.MouseOnCamera)]
    [InlineData(MouseMode.MouseOnCamera, MouseMode.MouseOnCamera)]
    [InlineData(MouseMode.Vanilla, MouseMode.Vanilla)]
    public void PassengerSeatUsesMouseOnCameraUnlessVanilla(MouseMode saved, MouseMode expected) =>
        Assert.Equal(expected, MouseModes.Effective(saved, flying: false));

    [Theory]
    [InlineData(MouseMode.FreeLookOnAlt)]
    [InlineData(MouseMode.MouseOnCamera)]
    [InlineData(MouseMode.Vanilla)]
    public void PilotKeepsTheSavedMode(MouseMode saved) =>
        Assert.Equal(saved, MouseModes.Effective(saved, flying: true));

    // Each press in a passenger seat changes what the seat does: it never lands on a mode that looks the same.
    [Theory]
    [InlineData(MouseMode.FreeLookOnAlt, MouseMode.Vanilla)]
    [InlineData(MouseMode.MouseOnCamera, MouseMode.Vanilla)]
    [InlineData(MouseMode.Vanilla, MouseMode.FreeLookOnAlt)]
    public void PassengerPressAlwaysChangesTheView(MouseMode saved, MouseMode expected)
    {
        var next = MouseModes.Next(saved, flying: false);
        Assert.Equal(expected, next);
        Assert.NotEqual(MouseModes.Effective(saved, false), MouseModes.Effective(next, false));
    }

    // Owner, 2026-12-13: a flight assist steering by gyro override gets the mouse in the hull's axes, as
    // vanilla, unless "Step aside for flight assist" is off; a seat that isn't flying never steers.
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    public void CameraRelativeSteeringStepsAsideForGyroOverride(bool flying, bool stepAside, bool gyrosOverridden, bool expected) =>
        Assert.Equal(expected, MouseModes.SteersRelativeToCamera(flying, stepAside, gyrosOverridden));

    [Fact]
    public void EveryModeHasItsOwnLabel()
    {
        Assert.Equal("free look on Alt", MouseModes.Label(MouseMode.FreeLookOnAlt));
        Assert.Equal("mouse on camera", MouseModes.Label(MouseMode.MouseOnCamera));
        Assert.Equal("vanilla camera", MouseModes.Label(MouseMode.Vanilla));
    }
}
