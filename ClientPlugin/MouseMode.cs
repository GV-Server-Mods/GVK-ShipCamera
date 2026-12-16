namespace ClientPlugin;

// The switch key cycles these in this order. Vanilla leaves the camera and the controls to the game.
// Saved in the config by name, so new modes go at the end.
public enum MouseMode
{
    FreeLookOnAlt,
    MouseOnCamera,
    Vanilla,
}

// Camera-relative steering, one Settings dropdown (owner, 2026-12-13: one setting, not two
// checkboxes). The dropdown shows these names split into words, in this order.
public enum CameraSteering
{
    Off,
    AlwaysOn,
    OnUnlessGyroOverride,
}

// Pure mode logic, kept free of game calls so the tests can reach it.
public static class MouseModes
{
    // A seat that isn't flying the grid uses mouse on camera, since its mouse can't fly the ship
    // (owner, 2026-12-06), unless the saved mode is vanilla.
    public static MouseMode Effective(MouseMode saved, bool flying) =>
        flying || saved == MouseMode.Vanilla ? saved : MouseMode.MouseOnCamera;

    // The next saved mode. In a seat that isn't flying, modes that look the same there are skipped,
    // so every press changes what the seat does.
    public static MouseMode Next(MouseMode saved, bool flying)
    {
        var shown = Effective(saved, flying);
        var next = saved;
        for (var i = 0; i < Count; i++)
        {
            next = (MouseMode)(((int)next + 1) % Count);
            if (Effective(next, flying) != shown)
                break;
        }

        return next;
    }

    // Owner, 2026-12-15, after flying WW2-WitM Flight Assist 1.4: always on by default. Its mouse aim
    // moves an aim point by the cockpit's mouse input, and in the hull's own axes that point moves
    // off the mouse's direction on screen whenever the picture banks less than the plane; its roll
    // comes from the keys only, so the remap's roll no longer reaches it. A config without the
    // step-aside value (the PluginHub build's) loads as this; one that saved it keeps its choice.
    public const CameraSteering SteeringDefault = CameraSteering.AlwaysOn;
    public const bool DefaultCameraRelative = SteeringDefault != CameraSteering.Off;
    public const bool DefaultStepAside = SteeringDefault == CameraSteering.OnUnlessGyroOverride;

    // The steering a seat uses: always on for a seat whose Custom Data asks for it (a
    // [Flight Assist] section with mouse aim, FlightAssist.SteersByPicture), else the setting.
    public static CameraSteering Effective(CameraSteering setting, bool flightAssistSeat) =>
        flightAssistSeat ? CameraSteering.AlwaysOn : setting;

    // Camera-relative steering (free look on Alt) applies only in the seat flying the grid, never
    // when Off, and with OnUnlessGyroOverride not while a gyro has override on: a
    // flight-assist script or mod then flies the ship and reads the cockpit's mouse and roll input
    // in the hull's own axes, so the camera-relative remap, and its roll part above all, turned
    // the plane on its own (owner, 2026-12-13). AlwaysOn keeps it on through an override.
    public static bool SteersRelativeToCamera(bool flying, CameraSteering steering, bool gyrosOverridden) =>
        flying && steering switch
        {
            CameraSteering.AlwaysOn => true,
            CameraSteering.OnUnlessGyroOverride => !gyrosOverridden,
            _ => false,
        };

    // The config keeps the two checkboxes' saved values (CameraRelativeSteering and
    // StepAsideForGyroOverride), so configs from older builds load unchanged, and the PluginHub
    // build, which reads only CameraRelativeSteering, still reads a config this build saved.
    public static CameraSteering SteeringFrom(bool cameraRelative, bool stepAside) =>
        !cameraRelative ? CameraSteering.Off
        : stepAside ? CameraSteering.OnUnlessGyroOverride
        : CameraSteering.AlwaysOn;

    // The saved values for a choice. Off leaves stepAside as it was.
    public static void SavedValues(CameraSteering steering, ref bool cameraRelative, ref bool stepAside)
    {
        cameraRelative = steering != CameraSteering.Off;
        if (cameraRelative)
            stepAside = steering == CameraSteering.OnUnlessGyroOverride;
    }

    public static string Label(MouseMode mode) => mode switch
    {
        MouseMode.MouseOnCamera => "mouse on camera",
        MouseMode.Vanilla => "vanilla camera",
        _ => "free look on Alt",
    };

    private static readonly int Count = System.Enum.GetValues(typeof(MouseMode)).Length;
}
