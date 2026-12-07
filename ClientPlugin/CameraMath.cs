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

    // Pitch of the orbit arm for a view pitch. The camera orbits the pivot until the arm reaches the
    // floor pitch (the camera at the ground floor), then holds there while only the view keeps
    // tilting. The blend eases the arm into that stop over blend degrees either side of it. The arm
    // pitch never decreases as the view pitch rises, so the camera never climbs back.
    public static float OrbitPitch(float viewPitchDeg, float floorPitchDeg, float blendDeg)
    {
        if (blendDeg <= 0f || viewPitchDeg <= floorPitchDeg - blendDeg)
            return Math.Min(viewPitchDeg, floorPitchDeg);

        var x = Math.Min(viewPitchDeg - (floorPitchDeg - blendDeg), 2f * blendDeg);
        return floorPitchDeg - blendDeg + x - x * x / (4f * blendDeg);
    }

    // Looking up, the arm trails the view by up to framing degrees, so the grid sits below the middle
    // of the screen instead of in it. The trail eases in and out (smoothstep) over 2 x framing plus
    // 2 x blend degrees, so the camera's swing slows without a kink at level view and never stops
    // (at least a quarter of the view's rate), so the arm never falls back.
    public static float FramedPitch(float viewPitchDeg, float framingDeg, float blendDeg)
    {
        if (viewPitchDeg <= 0f || framingDeg <= 0f)
            return viewPitchDeg;

        var width = 2f * framingDeg + 2f * Math.Max(blendDeg, 0f);
        if (viewPitchDeg >= width)
            return viewPitchDeg - framingDeg;

        var t = viewPitchDeg / width;
        return viewPitchDeg - framingDeg * t * t * (3f - 2f * t);
    }

    // Arm pitch at which a camera distance metres from the pivot sits at the ground floor;
    // heightAboveFloor is the pivot's height above that floor.
    public static float FloorPitch(double heightAboveFloor, double distance) =>
        distance <= 1e-6 ? 90f : MathHelper.ToDegrees((float)Math.Asin(MathHelper.Clamp(heightAboveFloor / distance, -1.0, 1.0)));

    // Turns the mouse part of the rotation indicator (X pitch, Y yaw, as MyShipController takes it)
    // into camera-relative steering: mouse X yaws about gravity's up and mouse Y pitches about the
    // camera's level right, whatever the hull's roll. The result is in the cockpit's own axes.
    // MyShipController.MoveAndRotate torques the gyros by -rotation / 20 about Right and Up and
    // -roll * 0.2 about Backward, hence roll = backward component / 4.
    public static void CameraRelativeSteer(Vector2 mouse, Vector3D cameraRight, Vector3D up,
        Vector3D hullRight, Vector3D hullUp, Vector3D hullBackward, out Vector2 rotation, out float roll)
    {
        var turn = cameraRight * mouse.X + up * mouse.Y;
        rotation = new Vector2((float)Vector3D.Dot(turn, hullRight), (float)Vector3D.Dot(turn, hullUp));
        roll = MathHelper.Clamp((float)Vector3D.Dot(turn, hullBackward) / 4f, -5f, 5f);
    }

    // How much gravity's up counts against the ship's up: 0 at or below spaceG, 1 at or above planetG,
    // smoothstep between, so the camera's up turns without a jump at the gravity edge.
    public static float GravityWeight(float gravityG, float spaceG, float planetG)
    {
        var t = MathHelper.Clamp((gravityG - spaceG) / Math.Max(planetG - spaceG, 1e-3f), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // Unit vector from turned toward to by fraction of the angle between them, along the shortest arc.
    // Opposite vectors turn about any perpendicular, so an upside-down ship still gets a defined up.
    public static Vector3D TurnToward(Vector3D from, Vector3D to, float fraction)
    {
        var axis = Vector3D.Cross(from, to);
        var angle = Math.Atan2(axis.Length(), Vector3D.Dot(from, to));
        if (angle < 1e-6)
            return from;

        axis = axis.LengthSquared() > 1e-12 ? Vector3D.Normalize(axis) : Vector3D.CalculatePerpendicularVector(from);
        return Vector3D.Normalize(Vector3D.TransformNormal(from, MatrixD.CreateFromAxisAngle(axis, angle * fraction)));
    }

    // Applies the shortest rotation that takes fromUp to toUp to v, so the camera's heading turns with
    // its up (a ship pitching in space) instead of being flattened onto the new level plane.
    public static Vector3D CarryWithUp(Vector3D v, Vector3D fromUp, Vector3D toUp)
    {
        var axis = Vector3D.Cross(fromUp, toUp);
        var sin = axis.Length();
        if (sin < 1e-9 || Vector3D.Dot(fromUp, toUp) < -0.999)
            return v;
        return Vector3D.TransformNormal(v, MatrixD.CreateFromAxisAngle(axis / sin, Math.Atan2(sin, Vector3D.Dot(fromUp, toUp))));
    }

    // Half the span of an oriented box along an axis.
    public static double HalfSpanAlong(Vector3D axis, Vector3D right, Vector3D boxUp, Vector3D backward, Vector3 halfExtents) =>
        Math.Abs(Vector3D.Dot(right, axis)) * halfExtents.X
        + Math.Abs(Vector3D.Dot(boxUp, axis)) * halfExtents.Y
        + Math.Abs(Vector3D.Dot(backward, axis)) * halfExtents.Z;

    // Orbit radius for a level heading on an ellipse with half length a along lengthAxis and half
    // width b along widthAxis (World of Warships style: farther behind a long ship, closer at its
    // sides). shape 0 makes it a circle of the larger half axis, 1 the grid's own proportions.
    public static double EllipseRadius(Vector3D heading, Vector3D lengthAxis, Vector3D widthAxis, double a, double b, float shape)
    {
        var round = Math.Max(a, b);
        a = Math.Max(round + (a - round) * shape, 0.5);
        b = Math.Max(round + (b - round) * shape, 0.5);
        var x = Vector3D.Dot(heading, lengthAxis) / a;
        var y = Vector3D.Dot(heading, widthAxis) / b;
        var s = Math.Sqrt(x * x + y * y);
        return s < 1e-9 ? round : 1.0 / s;
    }

    // Highest point of an oriented box, as a coordinate along up.
    public static double TopAlong(Vector3D up, Vector3D center, Vector3D right, Vector3D boxUp, Vector3D backward, Vector3 halfExtents) =>
        Vector3D.Dot(center, up)
        + Math.Abs(Vector3D.Dot(right, up)) * halfExtents.X
        + Math.Abs(Vector3D.Dot(boxUp, up)) * halfExtents.Y
        + Math.Abs(Vector3D.Dot(backward, up)) * halfExtents.Z;

    // A point above the centre of mass: level 0 is the centre of mass, 1 the top of the grids.
    public static Vector3D Pivot(Vector3D centerOfMass, Vector3D up, double topAlongUp, float level) =>
        centerOfMass + up * (Math.Max(topAlongUp - Vector3D.Dot(centerOfMass, up), 0.0) * level);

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

    // Signed yaw from one level heading to another, in degrees; positive turns left, as Yaw does.
    public static float YawBetween(Vector3D from, Vector3D to, Vector3D up) =>
        MathHelper.ToDegrees((float)Math.Atan2(Vector3D.Dot(Vector3D.Cross(from, to), up), Vector3D.Dot(from, to)));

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
