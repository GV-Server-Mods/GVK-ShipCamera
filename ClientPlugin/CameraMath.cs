using System;
using VRageMath;

namespace ClientPlugin;

// Pure camera math, kept free of game state so the unit tests can run it.
public static class CameraMath
{
    public const int WheelNotch = 120;
    public const float ZoomStepPerNotch = 1.15f;

    public static float ClampPitch(float pitchDeg, float minDeg, float maxDeg) =>
        MathHelper.Clamp(pitchDeg, minDeg, maxDeg);

    // Pitch of the orbit arm for a view pitch. Level or looking down, the camera orbits the pivot.
    // Looking up, the arm's rise slows to a stop over the blend angle and then holds, so the camera
    // stops dropping and stays there while only the view keeps tilting up. The arm pitch never
    // decreases as the view pitch rises, so the camera never climbs back.
    public static float OrbitPitch(float viewPitchDeg, float blendDeg)
    {
        if (viewPitchDeg <= 0f || blendDeg <= 0f)
            return Math.Min(viewPitchDeg, 0f);

        var p = Math.Min(viewPitchDeg, blendDeg);
        return p - p * p / (2f * blendDeg);
    }

    // Highest point of an oriented box, as a coordinate along up.
    public static double TopAlong(Vector3D up, Vector3D center, Vector3D right, Vector3D boxUp, Vector3D backward, Vector3 halfExtents) =>
        Vector3D.Dot(center, up)
        + Math.Abs(Vector3D.Dot(right, up)) * halfExtents.X
        + Math.Abs(Vector3D.Dot(boxUp, up)) * halfExtents.Y
        + Math.Abs(Vector3D.Dot(backward, up)) * halfExtents.Z;

    // The centre of mass raised to the top of the grids plus a margin.
    public static Vector3D Pivot(Vector3D centerOfMass, Vector3D up, double topAlongUp, float margin) =>
        centerOfMass + up * (Math.Max(topAlongUp - Vector3D.Dot(centerOfMass, up), 0.0) + margin);

    // Moves a point out from the planet centre until it is at least floor metres above the ground.
    public static Vector3D RaiseAboveGround(Vector3D position, Vector3D planetCenter, double groundRadius, float floor)
    {
        var offset = position - planetCenter;
        var radius = offset.Length();
        var minRadius = groundRadius + floor;
        if (radius >= minRadius || radius < 1e-6)
            return position;
        return planetCenter + offset * (minRadius / radius);
    }

    // Unit vector of v projected onto the plane normal to up; fallback when v is (nearly) along up.
    public static Vector3D Flatten(Vector3D v, Vector3D up, Vector3D fallback)
    {
        var flat = v - up * Vector3D.Dot(v, up);
        var length = flat.Length();
        if (length > 1e-3)
            return flat / length;

        flat = fallback - up * Vector3D.Dot(fallback, up);
        length = flat.Length();
        return length > 1e-6 ? flat / length : Vector3D.CalculatePerpendicularVector(up);
    }

    // Positive yaw turns left (counter-clockwise seen from above), as the cockpit head angles do.
    public static Vector3D Yaw(Vector3D heading, Vector3D up, float yawDeg)
    {
        var rotation = MatrixD.CreateFromAxisAngle(up, MathHelper.ToRadians(yawDeg));
        return Flatten(Vector3D.TransformNormal(heading, rotation), up, heading);
    }

    public static Vector3D Direction(Vector3D heading, Vector3D up, float pitchDeg)
    {
        var pitch = MathHelper.ToRadians(pitchDeg);
        return heading * Math.Cos(pitch) + up * Math.Sin(pitch);
    }

    public static float PitchOf(Vector3D direction, Vector3D up) =>
        MathHelper.ToDegrees((float)Math.Asin(MathHelper.Clamp(Vector3D.Dot(direction, up), -1.0, 1.0)));

    // Fraction of the remaining distance to close this frame for a lag time constant.
    public static float Follow(float dt, float lagSeconds) =>
        lagSeconds <= 0f ? 1f : 1f - (float)Math.Exp(-dt / lagSeconds);

    // Scroll up zooms in. The zoom is a multiple of the grid size.
    public static float Zoom(float zoom, int wheelDelta, float min, float max)
    {
        if (wheelDelta != 0)
            zoom *= (float)Math.Pow(ZoomStepPerNotch, -wheelDelta / (double)WheelNotch);
        return MathHelper.Clamp(zoom, min, max);
    }
}
