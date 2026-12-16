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
    // vanilla, with "on unless gyro override"; a seat that isn't flying never steers.
    [Theory]
    [InlineData(true, CameraSteering.Off, false, false)]
    [InlineData(true, CameraSteering.Off, true, false)]
    [InlineData(true, CameraSteering.AlwaysOn, false, true)]
    [InlineData(true, CameraSteering.AlwaysOn, true, true)]
    [InlineData(true, CameraSteering.OnUnlessGyroOverride, false, true)]
    [InlineData(true, CameraSteering.OnUnlessGyroOverride, true, false)]
    [InlineData(false, CameraSteering.Off, false, false)]
    [InlineData(false, CameraSteering.Off, true, false)]
    [InlineData(false, CameraSteering.AlwaysOn, false, false)]
    [InlineData(false, CameraSteering.AlwaysOn, true, false)]
    [InlineData(false, CameraSteering.OnUnlessGyroOverride, false, false)]
    [InlineData(false, CameraSteering.OnUnlessGyroOverride, true, false)]
    public void CameraRelativeSteeringFollowsTheSetting(bool flying, CameraSteering steering, bool gyrosOverridden, bool expected) =>
        Assert.Equal(expected, MouseModes.SteersRelativeToCamera(flying, steering, gyrosOverridden));

    // Saved configs: camera-relative off = Off; on with step-aside on = on unless gyro override; on
    // with step-aside off = always on.
    [Theory]
    [InlineData(false, true, CameraSteering.Off)]
    [InlineData(false, false, CameraSteering.Off)]
    [InlineData(true, true, CameraSteering.OnUnlessGyroOverride)]
    [InlineData(true, false, CameraSteering.AlwaysOn)]
    public void OldSavedValuesMapToTheDropdown(bool cameraRelative, bool stepAside, CameraSteering expected) =>
        Assert.Equal(expected, MouseModes.SteeringFrom(cameraRelative, stepAside));

    // Owner, 2026-12-15: always on by default. A fresh config reads it, and so does a config without
    // the step-aside value (the PluginHub build's): XmlSerializer keeps the field's default for it.
    [Fact]
    public void SteeringIsAlwaysOnByDefault()
    {
        Assert.Equal(CameraSteering.AlwaysOn, MouseModes.SteeringDefault);
        Assert.Equal(CameraSteering.AlwaysOn, MouseModes.SteeringFrom(MouseModes.DefaultCameraRelative, MouseModes.DefaultStepAside));
        Assert.Equal(CameraSteering.AlwaysOn, MouseModes.SteeringFrom(true, MouseModes.DefaultStepAside));
        Assert.Equal(CameraSteering.Off, MouseModes.SteeringFrom(false, MouseModes.DefaultStepAside));
    }

    // Owner, 2026-12-15: a seat with a [Flight Assist] section steers by the picture whatever the
    // setting, through a gyro override too; without one the setting applies.
    [Theory]
    [InlineData(CameraSteering.Off)]
    [InlineData(CameraSteering.AlwaysOn)]
    [InlineData(CameraSteering.OnUnlessGyroOverride)]
    public void AFlightAssistSeatAlwaysSteersByThePicture(CameraSteering setting)
    {
        Assert.Equal(CameraSteering.AlwaysOn, MouseModes.Effective(setting, flightAssistSeat: true));
        Assert.True(MouseModes.SteersRelativeToCamera(true, MouseModes.Effective(setting, true), gyrosOverridden: true));
        Assert.Equal(setting, MouseModes.Effective(setting, flightAssistSeat: false));
    }

    // Picking a choice saves values that read back as that choice, and the PluginHub build, which reads
    // only the camera-relative value, sees it off exactly when the choice is Off.
    [Theory]
    [InlineData(CameraSteering.Off)]
    [InlineData(CameraSteering.AlwaysOn)]
    [InlineData(CameraSteering.OnUnlessGyroOverride)]
    public void EveryChoiceRoundTripsThroughTheSavedValues(CameraSteering steering)
    {
        foreach (var startStepAside in new[] { false, true })
        {
            bool cameraRelative = true, stepAside = startStepAside;
            MouseModes.SavedValues(steering, ref cameraRelative, ref stepAside);
            Assert.Equal(steering, MouseModes.SteeringFrom(cameraRelative, stepAside));
            Assert.Equal(steering != CameraSteering.Off, cameraRelative);
        }
    }

    [Fact]
    public void DropdownListsTheChoicesInOrder() =>
        Assert.Equal(new[] { "Off", "AlwaysOn", "OnUnlessGyroOverride" }, System.Enum.GetNames(typeof(CameraSteering)));

    [Fact]
    public void EveryModeHasItsOwnLabel()
    {
        Assert.Equal("free look on Alt", MouseModes.Label(MouseMode.FreeLookOnAlt));
        Assert.Equal("mouse on camera", MouseModes.Label(MouseMode.MouseOnCamera));
        Assert.Equal("vanilla camera", MouseModes.Label(MouseMode.Vanilla));
    }
}
