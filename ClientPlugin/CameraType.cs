using System;

namespace ClientPlugin;

// Owner, 2026-12-13: the camera's type. Rover keeps gravity's up on planets (with the loop view);
// Plane keeps the ship's up everywhere, as the space camera does. Saved in the config by name, so new
// types go at the end.
public enum CameraType
{
    Rover,
    Plane,
}

// Pure camera type logic, kept free of game calls so the tests can reach it.
public static class CameraTypes
{
    // The plane's framing sliders: their ranges match the rover's Pivot level and Chase angle.
    public const float PivotMin = 0f;
    public const float PivotMax = 150f;
    public const float ChaseMin = -45f;
    public const float ChaseMax = 15f;

    // The plane's framing defaults (PlaneFramingTests): the pivot a quarter of the way from the
    // centre of mass to the roof, and the camera 7 degrees above the flight line. That is the lowest
    // pivot and the flattest angle at which the plane's flight line, straight ahead of the nose,
    // stays at least 2 degrees clear of the hull's top on screen, both for a tall plane at the
    // starting zoom (3x) and for a typical fighter at the closest default zoom (1.5x). The plane
    // then sits 1 to 2 degrees below the middle of the screen.
    public const float PlanePivotDefault = 25f;
    public const float PlaneChaseDefault = -7f;

    // A switch of type eases the framing over the same second the view's turn between the level
    // camera and the ship camera takes (CameraMath.ManeuverCutSeconds), as a smoothstep.
    public const float SwitchSeconds = CameraMath.ManeuverCutSeconds;

    public struct Framing
    {
        // Pivot level in percent, chase angle and look-up framing in degrees.
        public float PivotLevel;
        public float ChasePitch;
        public float LookUpFraming;
    }

    // A type this build knows, else Rover.
    public static CameraType Known(CameraType type) => type == CameraType.Plane ? CameraType.Plane : CameraType.Rover;

    // The plane's framing from its two settings, kept in the sliders' range (NaN gives the default).
    // Look-up framing is off in a plane.
    public static Framing PlaneFraming(float pivotLevel, float chasePitch) => new Framing
    {
        PivotLevel = InRange(pivotLevel, PivotMin, PivotMax, PlanePivotDefault),
        ChasePitch = InRange(chasePitch, ChaseMin, ChaseMax, PlaneChaseDefault),
        LookUpFraming = 0f,
    };

    // The plane's share of the framing, one frame on: toward 1 in a plane and 0 in a rover, over
    // SwitchSeconds. snap jumps straight there (a new cockpit, or back from a pause).
    public static float StepShare(float share, bool plane, float dt, bool snap)
    {
        var target = plane ? 1f : 0f;
        if (snap || float.IsNaN(share))
            return target;

        var step = dt / SwitchSeconds;
        return share + Math.Max(-step, Math.Min(step, target - share));
    }

    // The framing at the plane's share: the rover's at 0 exactly, the plane's at 1, a smoothstep
    // between.
    public static Framing Mix(Framing rover, Framing plane, float share)
    {
        if (share <= 0f)
            return rover;
        if (share >= 1f)
            return plane;

        var t = share * share * (3f - 2f * share);
        return new Framing
        {
            PivotLevel = rover.PivotLevel + (plane.PivotLevel - rover.PivotLevel) * t,
            ChasePitch = rover.ChasePitch + (plane.ChasePitch - rover.ChasePitch) * t,
            LookUpFraming = rover.LookUpFraming + (plane.LookUpFraming - rover.LookUpFraming) * t,
        };
    }

    private static float InRange(float value, float min, float max, float fallback) =>
        float.IsNaN(value) ? fallback : Math.Max(min, Math.Min(max, value));
}
