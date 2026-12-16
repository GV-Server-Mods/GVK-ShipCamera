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

    // Owner, 2026-12-13: the look limits stopped the view dead (a dive past the look down limit
    // halted a 115 degrees a second swing in one frame). The view now slows into each limit over its
    // last LookLimitBand degrees, and never passes it.
    public const float LookLimitBand = 12f;

    // The band, narrowed when the limits are closer together than two bands.
    private static float LimitBand(float minDeg, float maxDeg) =>
        Math.Max(0f, Math.Min(LookLimitBand, (maxDeg - minDeg) * 0.5f));

    // A chase target eased into the limits: unchanged further in than the band, then bent smoothly
    // (same slope at the band's edge) so it nears the limit without reaching it, however far past it
    // the target goes.
    public static float SoftLimit(float targetDeg, float minDeg, float maxDeg)
    {
        var band = LimitBand(minDeg, maxDeg);
        if (band < 1e-3f)
            return MathHelper.Clamp(targetDeg, minDeg, maxDeg);

        var top = maxDeg - band;
        var bottom = minDeg + band;
        if (targetDeg > top)
            return top + band * (1f - (float)Math.Exp(-(targetDeg - top) / band));
        if (targetDeg < bottom)
            return bottom - band * (1f - (float)Math.Exp((targetDeg - bottom) / band));
        return targetDeg;
    }

    // A free-look pitch step: full speed further in than the band; inside it, a step toward the limit
    // shrinks with the room left, so the view slows to a stop at the limit. A step away is never slowed.
    public static float SoftLook(float pitchDeg, float stepDeg, float minDeg, float maxDeg)
    {
        var band = LimitBand(minDeg, maxDeg);
        if (stepDeg > 0f)
        {
            var room = maxDeg - pitchDeg;
            if (room <= 0f)
                return pitchDeg;
            if (room < band)
                stepDeg *= room / band;
            return Math.Min(pitchDeg + stepDeg, maxDeg);
        }

        if (stepDeg < 0f)
        {
            var room = pitchDeg - minDeg;
            if (room <= 0f)
                return pitchDeg;
            if (room < band)
                stepDeg *= room / band;
            return Math.Max(pitchDeg + stepDeg, minDeg);
        }

        return pitchDeg;
    }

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
    // It caps pitch and yaw together at full torque (rotation / 20 kept inside a circle of 1), and
    // the gyros cap roll on its own (MyGridGyroSystem clamps each axis to 1). On a hard flick with
    // the nose pitched, one cap hit first and the ship turned about a tilted axis, so the roll fell
    // behind the yaw and the bank drifted (owner, 2026-12-13). The whole turn is scaled down
    // instead, keeping its axis, and its strongest part still gets full torque (owner, 2026-12-06,
    // runbook K17: mouse roll stays at full strength).
    public const float FullTorqueInput = 20f;
    // Roll indicator per unit of turn about the cockpit's backward axis: 20 / 4 * 0.2 = 1 / 20 torque.
    public const float RollPerTurn = 4f;

    public static void CameraRelativeSteer(Vector2 mouse, Vector3D cameraRight, Vector3D up,
        Vector3D hullRight, Vector3D hullUp, Vector3D hullBackward, out Vector2 rotation, out float roll)
    {
        var turn = cameraRight * mouse.X + up * mouse.Y;
        var pitch = Vector3D.Dot(turn, hullRight);
        var yaw = Vector3D.Dot(turn, hullUp);
        var along = Vector3D.Dot(turn, hullBackward);
        var load = Math.Max(Math.Sqrt(pitch * pitch + yaw * yaw), Math.Abs(along)) / FullTorqueInput;
        var scale = load > 1.0 ? 1.0 / load : 1.0;
        rotation = new Vector2((float)(pitch * scale), (float)(yaw * scale));
        roll = MathHelper.Clamp((float)(along * scale) / RollPerTurn, -5f, 5f);
    }

    // Which up the camera uses: gravity's on planets, the ship's in space, with a hard cut between
    // (owner, 2026-12-07: the blend through the gravity edge made dogfights dizzying; cut like Kerbal
    // Space Program). It cuts to gravity's up once gravity holds at or above planetG, and back to the
    // ship's once it holds at or below spaceG, each for holdSeconds, so a grid skimming one level
    // doesn't flicker between the two.
    public struct UpLatch
    {
        public bool Gravity;
        public float Pending;
    }

    // A fresh latch (taking a cockpit, back from first person) has no history: it picks by the
    // midpoint of the two levels with no wait.
    public static UpLatch FreshLatch(float gravityG, float spaceG, float planetG) =>
        new UpLatch { Gravity = gravityG >= (spaceG + planetG) * 0.5f };

    // The turn that takes the new up back to the old one, so the cut can be eased out (owner,
    // 2026-12-07: the instant cut yanked the camera). Opposite ups turn about the view direction,
    // a roll that keeps the view where it points.
    public static void CutArc(Vector3D fromUp, Vector3D toUp, Vector3D look, out Vector3D axis, out double angle)
    {
        axis = Vector3D.Cross(toUp, fromUp);
        var sin = axis.Length();
        angle = Math.Atan2(sin, Vector3D.Dot(toUp, fromUp));
        if (sin > 1e-6)
        {
            axis /= sin;
            return;
        }

        axis = look - toUp * Vector3D.Dot(look, toUp);
        axis = axis.LengthSquared() > 1e-6 ? Vector3D.Normalize(axis) : Vector3D.CalculatePerpendicularVector(toUp);
    }

    // The camera's up during the eased cut: the old up at progress 0, the new one at 1, smoothstep between.
    // Given any other vector it turns it by the same rotation, so a direction square to the new up
    // stays square to the eased one.
    public static Vector3D EaseUp(Vector3D toUp, Vector3D axis, double angle, float progress)
    {
        var t = MathHelper.Clamp(progress, 0f, 1f);
        var left = angle * (1.0 - t * t * (3.0 - 2.0 * t));
        return left < 1e-9 ? toUp : Vector3D.Normalize(Vector3D.TransformNormal(toUp, MatrixD.CreateFromAxisAngle(axis, left)));
    }

    // Returns true on the frame the latch cuts.
    public static bool UpdateLatch(ref UpLatch latch, float gravityG, float spaceG, float planetG, float dt, float holdSeconds)
    {
        var other = latch.Gravity ? gravityG <= spaceG : gravityG >= planetG;
        latch.Pending = other ? latch.Pending + dt : 0f;
        if (latch.Pending < holdSeconds)
            return false;

        latch.Gravity = !latch.Gravity;
        latch.Pending = 0f;
        return true;
    }

    // Owner, 2026-12-13: in a backward loop the level camera spun round the plane, because the nose's
    // direction across the ground flips as it passes straight up. Once the nose goes past the nose-up
    // angle (75 degrees) or the nose-down angle (60), in a loop or a split-S, the camera uses the
    // ship's up instead, as in space, and rolls over the top with the plane. It keeps the ship's up
    // while the plane stays inverted after that, and leaves it once the plane is upright again
    // (rolled under 80 degrees, nose 10 degrees under its side's angle). A roll alone never switches: a barrel roll or inverted flight reached by rolling
    // keeps the level horizon (owner, 2026-12-13: the switch yanked the camera in a barrel roll).
    // The gap between the entry and exit levels keeps a hull near a level from switching back and
    // forth; there is no timed wait (owner: "quick but smooth transitions").
    // Owner, 2026-12-13: a loop flown with some bank never got its nose past 75 degrees (a 15 degree
    // bank tops out at exactly 75), so the camera spun over the top as before. The camera also switches
    // when the plane goes over the top: nose 15 degrees under its side's angle (at least
    // ManeuverOverTopMinDeg) with the plane tilted more than 90 degrees from upright.
    // Owner, 2026-12-13: the nose angles are settings, one for nose up and one for nose down
    // (Config.InvertedNoseUp, InvertedNoseDown), each used on its own side. The tilted-over entry is
    // ManeuverOverTopGapDeg under the angle and the exit ManeuverExitGapDeg under it. The tilted-over
    // entry never goes under ManeuverOverTopMinDeg: a wide barrel roll (30 degrees a second of roll
    // with a 40 degree a second pull) has its nose 53.5 degrees up or down while upside down, and a
    // rover tumbling down a steep slope on its roof is no loop either. The angles themselves stop at
    // ManeuverOverTopMinDeg too, and the nose-down angle at ManeuverNoseDownMaxDeg: an 85 degree dive
    // with a higher angle never switches, and the level camera flips through its bottom (a one-frame
    // change of 28.6, over the limit of 25).
    public const double ManeuverNoseUpDeg = 75.0;
    public const double ManeuverNoseDownDeg = 60.0;
    public const double ManeuverNoseUpMaxDeg = 89.0;
    public const double ManeuverNoseDownMaxDeg = 82.0;
    public const double ManeuverOverTopGapDeg = 15.0;
    public const double ManeuverOverTopMinDeg = 57.0;
    public const double ManeuverExitGapDeg = 10.0;
    public const double ManeuverOverTopTiltDeg = 90.0;
    public const double ManeuverTiltExitDeg = 80.0;
    // How long the turn between the level camera and the ship camera for a loop takes, as a
    // smoothstep (owner, 2026-12-13: a quarter second was far too fast); see CameraRig.
    public const float ManeuverCutSeconds = 1f;

    // A nose angle setting kept in its range; 0 or NaN gives the default.
    public static double NoseAngle(float setting, double defaultDeg, double maxDeg) =>
        setting > 0f ? MathHelper.Clamp(setting, ManeuverOverTopMinDeg, maxDeg) : defaultDeg;

    // was is the state on the last frame: it picks the entry rule or the exit rule. upDeg and downDeg
    // are the nose angles above and below the horizon.
    public static bool Maneuvering(Vector3D hullUp, Vector3D hullForward, Vector3D gravityUp, bool was,
        double upDeg = ManeuverNoseUpDeg, double downDeg = ManeuverNoseDownDeg)
    {
        var pitch = PitchOf(hullForward, gravityUp);
        var nose = Math.Abs(pitch);
        var angle = pitch >= 0f ? upDeg : downDeg;
        var tilt = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(hullUp, gravityUp), -1.0, 1.0)));
        if (!was)
            return nose > angle || (nose > Math.Max(angle - ManeuverOverTopGapDeg, ManeuverOverTopMinDeg) && tilt > ManeuverOverTopTiltDeg);

        return tilt > ManeuverTiltExitDeg || nose > angle - ManeuverExitGapDeg;
    }

    // Owner, 2026-12-13: a marker while the camera rides the ship's up for a loop. Its opacity is the
    // ship camera's share of the view (CameraRig.ShipShare), so it fades in and out with the turn.
    public const string ShipUpLabel = "INVERTED VIEW";

    // The axis mouse up and down pitch about: the hull's heading on the camera's up, turned to its
    // right. The camera's own right lags the hull in a hard turn, and pitching about it mixed roll
    // into a pull-up (owner, 2026-12-13). With the ship's up (a loop) this is simply the ship's right.
    public static Vector3D SteeringRight(Vector3D hullHeading, Vector3D up, Vector3D fallback) =>
        Vector3D.Cross(Flatten(hullHeading, up, fallback), up);

    // Bank hold (owner, 2026-12-13: a fast pitch and yaw flick left the ship badly banked). The mouse
    // asks the gyros for an angular acceleration, but the ship's spin stays fixed in the world: as the
    // ship yaws, the pitch spin it already has is left about the old wing line, which now points
    // partly along the nose, so part of it becomes a roll nothing asked for. It keeps building after
    // the mouse stops, while the ship coasts and the gyros brake the whole spin together. The hold
    // opposes the spin about the level fore-and-aft axis and the bank drifted since the mouse turn
    // began, for the turn and BankHoldSettleSeconds after it. It is written as an angular
    // acceleration (a critically damped pull back to the starting bank) divided by the acceleration
    // the gyros give at full input, so a light fighter and a heavy plane settle alike.
    public const double BankRateGain = 24.0;
    public const double BankAngleGain = 144.0;
    // Indicator units: 0.8 of full roll, so the hold never takes all of the gyros.
    public const double BankHoldCap = 16.0;
    public const float BankHoldSettleSeconds = 0.6f;
    // With the wings within about 6 degrees of vertical there is no level wing line to hold.
    public const double BankHoldMinWingCos = 0.1;
    // MyGridGyroSystem.UpdateGyros divides the gyro torque by the largest principal inertia, but never
    // by less than this (its INV_TENSOR_MAX_LIMIT), and scales each axis by its inertia, so every
    // axis gets the same acceleration at full input.
    public const double GyroInertiaFloor = 125000.0;

    public static double FullAcceleration(double gyroForce, double largestInertia) =>
        gyroForce / Math.Max(largestInertia, GyroInertiaFloor);

    // The wing line's tilt above the camera's level, in radians.
    public static double Bank(Vector3D hullRight, Vector3D up) =>
        Math.Asin(MathHelper.Clamp(Vector3D.Dot(hullRight, up), -1.0, 1.0));

    // Q/E or key and gamepad steering take the bank over; otherwise the hold runs through a mouse turn
    // and the settle time after it. A negative time (a frame count lower than the last steer's, as in
    // a world loaded after another) never holds.
    public static bool BankHoldActive(bool keysUsed, bool started, float secondsSinceMouse) =>
        !keysUsed && started && secondsSinceMouse >= 0f && secondsSinceMouse <= BankHoldSettleSeconds;

    // Review of PR #10, 2026-12-14: the bank hold's state (ShipCamera.HoldBank): the bank when the
    // mouse turn began, and the gameplay frame the mouse last steered on. Forgotten on every seat
    // change, release and world unload: kept, a turn begun just before leaving a seat (or a world)
    // rolled the next ship toward the old one's bank. Review of main, 2026-12-15: also forgotten when a
    // frame passes without a step (Alt free look, first person, another plugin holding the mouse): the
    // player may have rolled the ship meanwhile, and the hold would roll it back to the old bank.
    public struct BankHoldState
    {
        public double? Start;
        public int LastSteerFrame;
        public int LastStepFrame;

        public bool Pending => Start.HasValue;

        public void Forget()
        {
            Start = null;
            LastSteerFrame = 0;
            LastStepFrame = 0;
        }

        // Whether the hold runs this frame (frameSeconds is one frame's length); clears the start
        // when it doesn't. A second step on the same frame counts as no gap.
        public bool Step(int frame, bool steering, bool keysUsed, float frameSeconds)
        {
            if (frame - LastStepFrame > 1 || frame < LastStepFrame)
                Start = null;
            LastStepFrame = frame;

            if (steering)
                LastSteerFrame = frame;

            if (BankHoldActive(keysUsed, steering || Start.HasValue, (frame - LastSteerFrame) * frameSeconds))
                return true;

            Start = null;
            return false;
        }
    }

    // The hold as a turn in indicator units, on the same world axes as CameraRelativeSteer's turn.
    public static Vector3D BankHoldTurn(Vector3D hullRight, Vector3D up, Vector3D angularVelocity, double bankDrift, double fullAcceleration)
    {
        var axis = Vector3D.Cross(hullRight, up);
        var length = axis.Length();
        if (length < BankHoldMinWingCos || fullAcceleration <= 1e-6)
            return Vector3D.Zero;

        axis /= length;
        var acceleration = BankRateGain * Vector3D.Dot(angularVelocity, axis) + BankAngleGain * bankDrift;
        return axis * MathHelper.Clamp(FullTorqueInput * acceleration / fullAcceleration, -BankHoldCap, BankHoldCap);
    }

    // Adds a turn to the steering input in the cockpit's axes, as CameraRelativeSteer does, without
    // its scaling: the game caps pitch and yaw together and the gyros cap roll on its own. rollOnly,
    // for the settle after the mouse stops, keeps just the roll: MyGridGyroSystem brakes an axis only
    // while its input is zero or against the spin, so hold input on pitch or yaw would let the ship
    // coast on in its turn.
    public static void AddTurn(Vector3D turn, Vector3D hullRight, Vector3D hullUp, Vector3D hullBackward, bool rollOnly,
        ref Vector2 rotation, ref float roll)
    {
        if (!rollOnly)
            rotation += new Vector2((float)Vector3D.Dot(turn, hullRight), (float)Vector3D.Dot(turn, hullUp));
        roll += (float)(Vector3D.Dot(turn, hullBackward) / RollPerTurn);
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

    // The orientation the HUD's artificial horizon reads while this camera drives. The game tilts the line
    // by the Right and Up rows and moves it from the ship's crosshair by Forward·up x 0.45 x viewport height
    // in third person (MyGuiScreenHudSpace.DrawArtificialHorizonAndAltitude). Right and Up are the view's,
    // so the line lies level when the view doesn't roll; Forward is the hull's, so the line moves with the
    // vehicle's pitch by the game's own rule and sits on the crosshair when the nose is level, as in vanilla.
    public static MatrixD HorizonMatrix(MatrixD view, Vector3D hullForward)
    {
        view.Forward = hullForward;
        return view;
    }

    // Owner, 2026-12-13: a rover shook in and out under hard acceleration with Position lag 0. Each
    // wheel is its own grid, a corner wheel usually sets the measured size, and the camera distance is
    // size times zoom, so wheel chatter went straight into the distance. The measured shape (size,
    // roof height, half length and half width, all in the vehicle's own axes) is now smoothed: a
    // critically damped follow, so a real change of shape (a turret swinging, a rotor docking) eases in
    // over about half a second and a 10 Hz wobble is cut to under a hundredth. It smooths numbers, not
    // the camera's place, so the camera still follows the vehicle without lag.
    public const float ShapeSmoothSeconds = 0.35f;

    public struct Smoothed
    {
        public double Value;
        public double Rate;
    }

    // One step of the shape smoothing toward measured (the common SmoothDamp form, Game Programming Gems 4,
    // stable at any frame time); snap jumps straight to it. A steady measure gives back exactly that measure.
    public static double SmoothShape(ref Smoothed shape, double measured, float dt, bool snap)
    {
        if (snap || dt <= 0f)
        {
            shape.Value = measured;
            shape.Rate = 0.0;
            return measured;
        }

        var omega = 2.0 / ShapeSmoothSeconds;
        var x = omega * dt;
        var decay = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x);
        var gap = shape.Value - measured;
        var push = (shape.Rate + omega * gap) * dt;
        shape.Rate = (shape.Rate - omega * push) * decay;
        shape.Value = measured + (gap + push) * decay;
        return shape.Value;
    }

    // Fraction of the remaining distance to close this frame for a lag time constant.
    public static float Follow(float dt, float lagSeconds) =>
        lagSeconds <= 0f ? 1f : 1f - (float)Math.Exp(-dt / lagSeconds);

    // How fast the chase (free look on Alt, Alt released) closes the gap to the vehicle, per second:
    // a lag time constant of 1 / rate. Owner, 2026-12-13: the yaw lagged a turn like vanilla's, so it
    // went from 6 to 10 (behind a steady 90 degrees per second turn by 8 degrees instead of 14). Owner,
    // later that day: pitch lag the same as yaw's, everywhere, so pitch went from 6 to 10 as well. A
    // rover's nose bouncing over bumps now moves the view a little more.
    public const float YawChaseRate = 10f;
    public const float PitchChaseRate = YawChaseRate;

    // One frame of the chase: the camera's level heading toward the target heading, and its view
    // pitch toward the target pitch.
    public static Vector3D ChaseHeading(Vector3D heading, Vector3D target, Vector3D up, float dt) =>
        Flatten(Vector3D.Lerp(heading, target, Follow(dt, 1f / YawChaseRate)), up, heading);

    public static float ChasePitch(float pitch, float target, float dt) =>
        pitch + (target - pitch) * Follow(dt, 1f / PitchChaseRate);

    // Owner, 2026-12-13: in the loop view the pitch was locked rock solid to the vehicle while yaw
    // lagged. With the ship's up the chase target never moves (the nose is always level on its own
    // up), so the camera instead trails each frame's pitch of the hull, and ChasePitch brings it back.
    // The trail is the hull's step scaled so that, with the chase after it, the camera sits as far
    // behind a steady pull as a continuous chase would (rate / PitchChaseRate) at any frame rate.
    public static float PitchTrail(float stepDeg, float dt)
    {
        if (dt <= 0f)
            return stepDeg;

        var kept = (float)Math.Exp(-PitchChaseRate * dt);
        return stepDeg * (1f - kept) / (PitchChaseRate * dt * kept);
    }

    // How far the hull's nose turned up about its own right axis from lastHull to hull, in degrees
    // (negative down). A roll or a yaw turns it by nothing.
    public static float NosePitchStep(MatrixD lastHull, MatrixD hull)
    {
        var right = hull.Right;
        var from = lastHull.Forward - right * Vector3D.Dot(lastHull.Forward, right);
        var to = hull.Forward - right * Vector3D.Dot(hull.Forward, right);
        if (from.LengthSquared() < 1e-12 || to.LengthSquared() < 1e-12)
            return 0f;

        return (float)MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(Vector3D.Cross(from, to), right), Vector3D.Dot(from, to)));
    }

    // Owner, 2026-12-14: speed pull-back (plane camera). At speed the camera sits farther back so the
    // plane and the way ahead stay in view. The setting is how much farther, in percent of the
    // camera's distance, at the world's top speed for the grid's size (MyGridPhysics: the
    // environment's SmallShipMaxSpeed or LargeShipMaxSpeed). Nothing below PullBackStartShare of that
    // speed, a smoothstep from there to the top speed. The share then follows with a critically
    // damped follow over PullBackSeconds (63% of a sudden change in 1.1 s, 90% in 1.9 s), so a boost
    // or a stall never snaps the camera. Distance only: the view's direction, and so the aim and the
    // steering, never change. Owner, 2026-12-14, after flying it: twice the zoom's distance was
    // excessive, so the setting tops out at 50% (1.5 times the zoom's distance) and the pull-back
    // never takes the camera past PullBackMaxMetres.
    public const float PullBackStartShare = 0.25f;
    public const float PullBackSeconds = 1f;
    public const float PullBackMax = 50f;
    public const double PullBackMaxMetres = 120.0;
    // When the world's top speed can't be read: the game's default for both grid sizes.
    public const float PullBackFallbackSpeed = 100f;

    // The share of the distance to add for a speed in metres a second (any frame: SE's planets don't
    // move, so the world's frame is the planet's), 0 to percent / 100.
    public static double PullBackTarget(double speed, double topSpeed, float percent)
    {
        if (!(percent > 0f) || !(speed > 0.0))
            return 0.0;
        if (!(topSpeed > 1.0) || double.IsInfinity(topSpeed))
            topSpeed = PullBackFallbackSpeed;

        var start = topSpeed * PullBackStartShare;
        var t = MathHelper.Clamp((speed - start) / (topSpeed - start), 0.0, 1.0);
        return Math.Min(percent, PullBackMax) / 100.0 * t * t * (3.0 - 2.0 * t);
    }

    // One step of the share toward target, as SmoothShape; snap jumps to it. A steady target gives
    // back exactly that target, so at 0 the share stays exactly 0.
    public static double StepPullBack(ref Smoothed share, double target, float dt, bool snap)
    {
        if (snap || dt <= 0f || (share.Value == target && share.Rate == 0.0))
        {
            share.Value = target;
            share.Rate = 0.0;
            return target;
        }

        var omega = 2.0 / PullBackSeconds;
        var x = omega * dt;
        var decay = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x);
        var gap = share.Value - target;
        var push = (share.Rate + omega * gap) * dt;
        share.Rate = (share.Rate - omega * push) * decay;
        share.Value = Math.Max(0.0, target + (gap + push) * decay);
        // Settled (within a hundredth of a millimetre at 10 metres): exactly the target.
        if (Math.Abs(share.Value - target) < 1e-6 && Math.Abs(share.Rate) < 1e-5)
        {
            share.Value = target;
            share.Rate = 0.0;
        }

        return share.Value;
    }

    // Review of PR #10, 2026-12-14: the target share cut to what the distance has room for under
    // maxDistance, before the easing. Capped only after it (PulledBack), a large zoom's camera ran into
    // 120 m at up to 5.5 m/s and stopped dead in one frame; now it eases in there.
    public static double RoomForPullBack(double target, double distance, double maxDistance) =>
        distance > 0.0 && target > 0.0 ? Math.Min(target, Math.Max(0.0, maxDistance / distance - 1.0)) : target;

    // The camera's distance with the pull-back share added (at most PullBackMax percent), up to
    // maxDistance (never below the distance without it). Without a share it is the distance, exactly.
    public static double PulledBack(double distance, double share, double maxDistance) =>
        share > 0.0 ? Math.Min(distance * (1.0 + Math.Min(share, PullBackMax / 100.0)), Math.Max(distance, maxDistance)) : distance;

    // Scroll up zooms in. The zoom is a multiple of the grid size.
    public static float Zoom(float zoom, int wheelDelta, float min, float max)
    {
        if (wheelDelta != 0)
            zoom *= (float)Math.Pow(ZoomStepPerNotch, -wheelDelta / (double)WheelNotch);
        return MathHelper.Clamp(zoom, min, max);
    }
}
