using System;
using VRageMath;

namespace ClientPlugin;

// Where the camera looks, kept free of game state so the tests can fly it frame by frame: the up it
// uses (gravity's on planets, the ship's in space, through a loop and in the plane camera), the eased
// cut at the gravity edge, the loop turn, the chase and free look. ShipCamera feeds it one Input a game frame and places
// the camera from Heading, Up and Pitch.
public sealed class CameraRig
{
    // How long the cut at the gravity edge takes (owner, 2026-12-07: an instant cut yanked the camera).
    public const float LatchCutSeconds = 1f;

    // Owner, 2026-12-13: the loop turn still jerked. During the turn the rig runs two cameras side by
    // side, the level one (gravity's up) and the ship one (the ship's up), and shows a blend of their
    // views. The blend's share follows a smoothstep over CameraMath.ManeuverCutSeconds, so it starts
    // and stops slowly. The level camera's targets freeze at the start of the turn in, so it can't flip
    // as the nose passes straight up. When the loop ends before the turn into it has (a split-S), the turn in still
    // finishes first: the level camera stopped following at its start, and the plane has turned round
    // since. A turn out cut short by a new loop reverses: the share's speed turns round over
    // TurnReverseSeconds instead of at once, through zero and on to the turn in's full speed.
    public const float TurnReverseSeconds = 0.25f;

    // Owner, 2026-12-13: near straight up or down, the nose's direction across the ground swings fast
    // with any bank, and the camera swung sideways with it. As the nose climbs from SteepNoseStartDeg
    // to SteepNoseFullDeg (where the loop view starts anyway), the level camera turns from that
    // direction to the level line through the plane's up and forward, which a banked pull doesn't
    // move. The line holds only while the wings are near level: it fades out as they tilt from
    // LineWingFullDeg to LineWingNoneDeg (a knife edge in a barrel roll), and as the plane tilts past
    // upside down, from 90 degrees to LineFadedTiltDeg, where it points back the way the plane came.
    // With the nose past the tilted-over entry (CameraMath.Maneuvering) the loop view has started by
    // then.
    public const double SteepNoseStartDeg = 30.0;
    public const double SteepNoseFullDeg = 75.0;
    public const double LineWingFullDeg = 30.0;
    public const double LineWingNoneDeg = 60.0;
    public const double LineFadedTiltDeg = 100.0;

    // The blend's roll of the picture peaks at this speed (degrees a second): a turn with some roll
    // to make (the turn out of a banked loop) stretches past ManeuverCutSeconds. A loop has no roll
    // to make and keeps the one second. Owner, 2026-12-13: every motion of the turn starts and stops
    // slowly. The stretch keeps the roll on the share's S-curve; a flat cap at 70 reached its speed in
    // a few frames and stopped as sharply.
    public const double TurnRollDegPerSec = 90.0;

    // Owner, 2026-12-13: a split-S took too long to turn the picture upright (three seconds at the
    // roll's 90 degrees a second, then 2.3, "still just a little too slow to catch up"). A turn that
    // starts with more than BigRollDeg of roll to make takes BigTurnSeconds instead, on a flat-topped
    // S-curve (BigShare): the share speeds up over the turn's first BigEaseIn, runs steady, and slows
    // to a stop over its last BigEaseOut, each ramp a smoothstep of speed. At the same length it peaks
    // lower than a smoothstep (1.33 times its average speed, not 1.5). The owner chose speed over
    // swing: after the loop view ends the camera turns up to 1.65 times as fast as the plane
    // (TransitionTests). The longer end keeps the mouse's steering axes within 3.5 degrees a frame
    // (RigTests); a longer start would turn the camera a little slower against the plane (1.60) but
    // step the axes 3.8.
    public const double BigRollDeg = 100.0;
    public const float BigTurnSeconds = 1.9f;
    public const float BigEaseIn = 0.2f;
    public const float BigEaseOut = 0.3f;

    // Owner, 2026-12-13: entering and leaving the loop view, the camera's place round the plane (the
    // pivot's raise and the Look-up framing's drop of the arm) moved within the view's one-second
    // turn, mostly in its first half: at full framing the plane shifted some 13 degrees on screen in
    // about half a second. The place now has its own ease over this many seconds (a smoothstep), so
    // it moves slower. Steady flight, in either view, is placed as before. Owner, 2026-12-13: two
    // seconds felt slow; 1.5 is the shortest that keeps the plane's shift on screen within
    // PlacementTests' target (0.25 degrees a frame) at full framing.
    public const float PlaceEaseSeconds = 1.5f;

    // The blend's roll is followed while the rest of the turn is under 120 degrees and held once it
    // passes 150 (see Blend): the cosines of half those angles.
    public const double RollClearCos = 0.5;
    public const double RollHeldCos = 0.259;

    // Owner, 2026-12-14: roll lag and bank share, the plane camera only (Roll). The picture rolls about
    // the look line and nothing else moves: Heading, Up, Pitch and the steering axes stay the hull's.
    // Bank share is measured against the horizon (gravity's up seen along the look line). It fades
    // to full follow as the look nears straight up or down (SteepLook*), where the horizon has no
    // clear direction, and as the bank nears upside down (BankFade*), where a part of the bank
    // would flip from one side to the other, so loops, split-S, knife edges and climbs pass without
    // a flip. The look's fade started at 60 degrees, then 45: from 60, the bank seen along the look
    // line in a banked loop grew so fast through the fade that the picture jerked. Owner, 2026-12-15:
    // it is a smootherstep from 40 to 85 (SteepFade), as steep at its middle as the smoothstep from
    // 45 to 80 it replaced, and the bank's fade a smoothstep.
    // Past 45 degrees of bank the picture rolls faster than the plane, up to 2.2 times at bank share
    // 0 (RollTests). In space there is no horizon, so the camera copies the whole bank, as before:
    // any other reference would drift as the ship tumbles.
    public const double SteepLookStartDeg = 40.0;
    public const double SteepLookFullDeg = 85.0;
    public const double BankFadeStartDeg = 45.0;
    public const double BankFadeFullDeg = 180.0;

    // Roll lag is a critically damped follow (it settles without swinging past the plane) whose
    // delay behind a steady roll is the lag setting. So the camera can never trail far, the follow
    // stiffens with the roll's speed: a steady roll leaves it RollCapDeg * tanh(speed * lag /
    // RollCapDeg) behind, the lag itself for a slow roll and under RollCapDeg for a fast one; a roll
    // that speeds up suddenly passes it by a few degrees for a moment (RollTests). A hard cap on the
    // angle braked or yanked the camera when a fast roll stopped or started.
    public const double RollCapDeg = 45.0;

    // A change of either setting, or of camera type, eases them over about a second: three smoothing
    // stages in a row, each this many seconds, start and stop softly (no step in the picture's roll
    // speed or its change) and are 98% of the way there after one second.
    public const float RollEaseStage = 0.133f;

    // Owner, 2026-12-15: aiming (free look, the chase) moves the bank share's offset, fastest as the
    // look passes the steep-look fade (SteepLook*): sweeping free look there while rolling changed
    // the picture's spin by up to 97 degrees a second in one frame at bank share 0. That part of the
    // offset trails by this many seconds (AimTrail), so the spin changes smoothly (27 at most in the
    // same sweep; FreeLookRollTests). The ship's part follows at once, so roll lag 0 stays 0. At 0.25
    // the trail let a barrel roll at bank share 50 roll the picture back a little as the chase settled.
    public const double OffsetLookLag = 0.15;

    public struct Settings
    {
        public float PitchMin;
        public float PitchMax;
        public float ChasePitch;
        public bool ReturnToCenter;
        // Look-up framing and its blend (CameraMath.FramedPitch), for ArmPitch.
        public float Framing;
        public float FramingBlend;
        // Inverted view off: no new loops, the level camera (Config.InvertedView).
        public bool LevelOnly;
        // The nose angles the loop view starts at (Config.InvertedNoseUp, InvertedNoseDown); 0 is
        // CameraMath's default, and CameraMath.NoseAngle keeps them in the sliders' range.
        public float NoseUpDeg;
        public float NoseDownDeg;
        // The plane camera (CameraType.Plane): the ship camera on planets too, as in space, so no loop
        // view, INVERTED VIEW label or bank hold. Switching it on or off on a planet turns the view
        // between the level camera and the ship camera as a loop does (Turn).
        public bool Plane;
        // The plane camera's roll (Roll): how late it banks after the plane in seconds
        // (CameraTypes.RollLagIn keeps it in range), and the part of the plane's bank against the
        // horizon it leaves out, 0 to 1 (CameraTypes.CalmBank). 0 and 0 are the camera without them.
        public float RollLag;
        public float CalmBank;
    }

    public struct Input
    {
        public MatrixD Hull;
        // The gravity latch's choice; GravityUp is used only on a planet.
        public bool OnPlanet;
        public Vector3D GravityUp;
        // Free look on Alt: only this mode takes the ship's up through a loop.
        public bool Chasing;
        // Alt held, or mouse on camera: the mouse aims, nothing chases.
        public bool FreeLook;
        // This frame's free-look turn in degrees: X up, Y left.
        public Vector2 Look;
        public Settings Settings;
        // The first frame, or the first after a pause: no easing.
        public bool Fresh;
        // A new cockpit: also aim behind it.
        public bool Take;
    }

    public Vector3D Heading = Vector3D.Forward;
    public Vector3D Up = Vector3D.Up;
    public float Pitch;
    // The angle from the chase view left by free look, kept when Alt is released and return to
    // center is off.
    public float YawOffset;
    public float PitchOffset;

    // The loop rule's state (CameraMath.Maneuvering). Never set in the plane camera.
    public bool Maneuver { get; private set; }

    // The plane camera is on (Settings.Plane).
    private bool plane;
    // The INVERTED VIEW label's opacity, and whether it is fading after a switch of camera type.
    private float label;
    private bool labelFading;
    // The ship camera's share is easing out after a switch from the plane camera, with no loop.
    private bool leftPlane;

    // The ship camera is wanted: for a loop, or for the plane camera.
    private bool ShipWanted => Maneuver || plane;

    private bool onPlanet;
    private Vector3D cutAxis;
    private double cutAngle;
    private float cutElapsed = LatchCutSeconds;

    // The loop turn: progress 0 is the level camera, 1 the ship camera; speed in progress a second.
    private float progress;
    private float speed;
    // The camera place's way from the level camera's (0) to the ship camera's (1): it follows
    // progress at no more than 1 / PlaceEaseSeconds a second.
    private float place;
    // The turn under way started with more than BigRollDeg of roll to make.
    private bool bigTurn;
    // A jump in the place's framing when a turn starts before the place's ease has finished (a camera
    // is re-aimed then): it is carried and fades out over PlaceEaseSeconds, so the place never jumps.
    private float carry;
    private float carryAge = PlaceEaseSeconds;
    private Vector3D levelHeading;
    private float levelPitch;
    private Vector3D shipHeading;
    private float shipPitch;
    private Vector3D levelTarget = Vector3D.Forward;
    private float levelNose;
    // The level camera's nose target's rate (degrees a second) while it follows the hull, and whether
    // it did last frame. When the target freezes for a loop turn it coasts to a stop from that rate
    // (CoastNose) instead of stopping dead, which braked the view hard at the turn's first frame.
    private float levelNoseRate;
    private bool noseFollowed;
    private bool noseFollowedLast;
    private MatrixD part = MatrixD.Identity;
    // The blend's last whole turn, its roll and the rest (see Blend), and the roll in degrees.
    private QuaternionD turn = QuaternionD.Identity;
    private QuaternionD rest = QuaternionD.Identity;
    private double twist;
    private double sweep;
    private Vector3D gravityUp = Vector3D.Up;
    private MatrixD lastHull = MatrixD.Identity;

    // The roll's state (Roll): the eased settings and their rates; the roll lag follow's angle
    // behind its target about the look line (degrees, target minus camera), its roll speed (degrees a
    // second) and the share of it shown; last frame's target; this frame's look line before the
    // camera aimed it (AimMain) with its heading and pitch, and whether it did.
    private Eased rollLag;
    private Eased lagShown;
    private Eased calmBank;
    private double lagAngle;
    private double rollSpeed;
    private AimTrail aimTrail;
    private Vector3D lastRollTarget;
    private Vector3D unaimedLook;
    private Vector3D unaimedHeading;
    private float unaimedPitch;
    private bool aimed;
    private bool rollStarted;

    // The picture's up: Up seen across the look line, rolled by bank share and roll lag in the plane
    // camera. ShipCamera places the view with it.
    public Vector3D ViewUp { get; private set; } = Vector3D.Up;

    // The picture's angle behind its roll target this frame, in degrees (0 without roll lag).
    public double RollBehind { get; private set; }

    // The picture's roll from Up about the look line, in degrees: bank share and roll lag together.
    // 0 exactly without them, and always in the rover camera once a switch has eased out.
    public double PictureRoll { get; private set; }

    // How far the bank share's offset trails aiming's change of it (AimTrail), in degrees per unit of
    // the setting. For the tests.
    internal double AimTrailBehind => aimTrail.Behind;

    private bool Easing => cutElapsed < LatchCutSeconds;

    public bool Turning => progress > 0f && progress < 1f;

    // The INVERTED VIEW label's opacity: the ship camera's share of the view on a planet, in the rover
    // camera. After a switch of camera type it fades to that share over ManeuverCutSeconds instead of
    // jumping, and the plane camera never shows it.
    public float ShipShare => label;

    // Holding gravity's up, with no cut or loop turn under way: the bank hold works only then.
    public bool Level => onPlanet && !Easing && progress <= 0f;

    public void Step(in Input input, float dt)
    {
        var hull = input.Hull;
        var lastUp = Up;
        noseFollowedLast = noseFollowed && !(input.Fresh || input.Take);
        noseFollowed = false;
        var s = input.Settings;
        aimed = false;
        var wasOnPlanet = onPlanet;
        onPlanet = input.OnPlanet;
        if (onPlanet)
            gravityUp = input.GravityUp;
        var fresh = input.Fresh || input.Take;
        var wasPlane = plane;
        plane = s.Plane;
        // The plane camera has no loops. Inverted view off stops new loops; one under way ends by the
        // usual exit, since leaving it at once could turn the camera out while the nose points
        // straight down (a one-frame change of 62 in a 120 degree a second loop).
        Maneuver = !plane && onPlanet && input.Chasing && (!s.LevelOnly || !fresh && Maneuver) && CameraMath.Maneuvering(hull.Up, hull.Forward, gravityUp, !fresh && Maneuver,
            CameraMath.NoseAngle(s.NoseUpDeg, CameraMath.ManeuverNoseUpDeg, CameraMath.ManeuverNoseUpMaxDeg),
            CameraMath.NoseAngle(s.NoseDownDeg, CameraMath.ManeuverNoseDownDeg, CameraMath.ManeuverNoseDownMaxDeg));

        if (fresh)
        {
            progress = ShipWanted ? 1f : 0f;
            speed = 0f;
            cutElapsed = LatchCutSeconds;
            Up = ModeUp(hull);
            if (input.Take)
            {
                Heading = CameraMath.Flatten(hull.Forward, Up, -hull.Up);
                Pitch = CameraMath.ClampPitch(CameraMath.PitchOf(hull.Forward, Up) + input.Settings.ChasePitch,
                    input.Settings.PitchMin, input.Settings.PitchMax);
                YawOffset = 0f;
                PitchOffset = 0f;
            }

            AimMain(input, hull, dt);
        }
        // Review of PR #10, 2026-12-14: the plane camera, settled on the ship's up, uses that up on
        // both sides of the gravity edge, so it crosses with no ease: the ease stopped the pitch trail
        // and held free look still in the world for a second.
        else if (onPlanet != wasOnPlanet && !(plane && progress >= 1f && !Easing) || Easing)
        {
            // The gravity edge: the up eases between gravity's and the ship's, and the view holds
            // still in the world while it does. A loop turn under way ends where it stands.
            if (onPlanet != wasOnPlanet)
            {
                progress = ShipWanted ? 1f : 0f;
                speed = 0f;
                CameraMath.CutArc(lastUp, ModeUp(hull), CameraMath.Direction(Heading, lastUp, Pitch), out cutAxis, out cutAngle);
                cutElapsed = 0f;
            }

            cutElapsed += dt;
            Up = CameraMath.EaseUp(ModeUp(hull), cutAxis, cutAngle, cutElapsed / LatchCutSeconds);
            var look = CameraMath.Direction(Heading, lastUp, Pitch);
            Heading = CameraMath.Flatten(look, Up, Heading);
            Pitch = CameraMath.PitchOf(look, Up);
            AimMain(input, hull, dt);
        }
        else if (onPlanet && (Turning || progress != (ShipWanted ? 1f : 0f)))
            Turn(input, hull, dt);
        else
        {
            Up = ModeUp(hull);
            Heading = CameraMath.CarryWithUp(Heading, lastUp, Up);
            if (!onPlanet || progress >= 1f)
                Pitch = Trail(Pitch, hull, input, dt);
            AimMain(input, hull, dt);
        }

        if (fresh || !onPlanet || onPlanet != wasOnPlanet)
        {
            place = progress;
            carry = 0f;
        }
        else
            place += MathHelper.Clamp(progress - place, -dt / PlaceEaseSeconds, dt / PlaceEaseSeconds);

        carryAge = Math.Min(carryAge + dt, PlaceEaseSeconds);
        ArmPitch = Pitch - PlaceDrop(input.Settings) - carry * CarryLeft;
        lastHull = hull;

        // Review of PR #10, 2026-12-14: after a switch from the plane camera the ship camera's share
        // eases out with no loop, and the label faded in to about half and out again in level
        // flight. It shows again, fading in, if a loop starts before the ease ends.
        var wasLeaving = leftPlane;
        leftPlane = !plane && !fresh && !Maneuver && progress > 0f && (leftPlane || wasPlane);
        var shown = onPlanet && !plane && !leftPlane ? Share(progress) : 0f;
        labelFading = !fresh && (labelFading || plane != wasPlane || wasLeaving && !leftPlane);
        if (labelFading)
        {
            var step = dt / CameraMath.ManeuverCutSeconds;
            label += MathHelper.Clamp(shown - label, -step, step);
            labelFading = label != shown;
        }
        else
            label = shown;

        Roll(s, fresh, dt);
    }

    // The picture's roll about the look line (see SteepLookStartDeg and RollKneeDeg). Without roll lag
    // and bank share it is exactly the camera's up seen across the look line.
    private void Roll(Settings s, bool fresh, float dt)
    {
        var look = CameraMath.Direction(Heading, Up, Pitch);
        // A switch of camera type eases the lag's share of the picture, not the lag: a lag eased to
        // nothing would stiffen the follow, and the picture would snap up to the plane. Out of the
        // plane camera the follow keeps its lag while its share fades.
        // Review of PR #10, 2026-12-14: a roll state that is not a number (it should never be) starts
        // afresh instead of spoiling every frame after it.
        if (!Finite(lastRollTarget) || !Finite(new Vector3D(lagAngle, rollSpeed, 0.0)) || !aimTrail.Finite)
            rollStarted = false;

        var snap = fresh || !rollStarted;
        // Review of PR #10, 2026-12-14: the follow always eases to the player's roll lag as it is now,
        // in the rover camera too (where its share fades out) and from a new seat. Kept from an earlier
        // plane camera, a lag of 0.6 ran for a second after switching a rover seat with roll lag 0 to
        // the plane camera.
        rollLag.Step(CameraTypes.RollLagIn(s.RollLag), dt, snap);
        lagShown.Step(plane ? 1f : 0f, dt, snap);
        calmBank.Step(plane && onPlanet ? MathHelper.Clamp(float.IsNaN(s.CalmBank) ? 0f : s.CalmBank, 0f, 1f) : 0f, dt, snap);
        var calm = calmBank.Value;
        var lag = rollLag.Value;
        var shown = lagShown.Value;

        // The bank share's offset is calm * (level - the aim trail): see BankLevel and OffsetLookLag.
        // Review of main, 2026-12-15: with no calm (the rover camera, space, bank share 100%) there is
        // no offset, so the level isn't worked out and the trail is cleared: a steep look in the plane
        // camera at share 100 or in space left a trail that showed as the calm eased in (a lower share,
        // or onto a planet). The rover camera's level picture has no bank to trail.
        var baseUp = AcrossLook(Up, look, Heading, Pitch);
        if (calm <= 0f)
            aimTrail = default;
        double offset;
        Vector3D target;
        if (fresh || !rollStarted || dt <= 0f)
        {
            rollSpeed = lagAngle = 0.0;
            aimTrail = default;
            offset = calm > 0f ? calm * BankLevel(look, baseUp) : 0.0;
            target = Rotate(baseUp, look, offset);
        }
        else
        {
            var fromLook = aimed ? unaimedLook : look;
            var fromUp = aimed ? AcrossLook(Up, unaimedLook, unaimedHeading, unaimedPitch) : baseUp;
            var level = calm > 0f ? BankLevel(look, baseUp) : 0.0;
            var fromLevel = aimed && calm > 0f ? BankLevel(unaimedLook, fromUp) : level;

            // Owner, 2026-12-14: the lag follows only the roll the ship gives the picture, measured
            // along the look line as it was before the camera aimed it this frame. Aiming (free look,
            // the chase) turns the target about the look line too, by the look's turn about the up
            // times the sine of its pitch, and the lag trailed that: 29 to 44 degrees of tilt off the
            // camera at lag 0.2 to 0.6, looking up and turning the look with the ship still. During a
            // loop turn or a switch of camera type the blend moves the look, so all of it counts.
            var shipOffset = calm > 0f ? calm * (fromLevel - aimTrail.Behind) : 0.0;
            var turned = RollAngle(lastRollTarget, Rotate(fromUp, fromLook, shipOffset), fromLook);
            if (double.IsNaN(turned) || double.IsInfinity(turned))
                turned = 0.0;

            // Owner, 2026-12-15: the bank share's offset follows the ship at once, and aiming's
            // change of it trails by OffsetLookLag.
            if (calm > 0f)
                aimTrail.Step(level - fromLevel, dt);
            offset = calm > 0f ? calm * (level - aimTrail.Behind) : 0.0;
            target = Rotate(baseUp, look, offset);
            if (lag > 0f && shown > 0f)
                FollowRoll(lagAngle, turned / dt, lag, dt);
            else
            {
                lagAngle = 0.0;
                rollSpeed = turned / dt;
            }
        }

        if (double.IsNaN(lagAngle) || double.IsInfinity(lagAngle) || double.IsNaN(rollSpeed) || double.IsInfinity(rollSpeed))
            lagAngle = rollSpeed = 0.0;

        RollBehind = lagAngle * shown;
        ViewUp = RollBehind == 0.0 ? target : Rotate(target, look, -RollBehind);
        PictureRoll = offset - RollBehind;
        if (!Finite(ViewUp) || double.IsNaN(PictureRoll))
        {
            lagAngle = rollSpeed = RollBehind = PictureRoll = 0.0;
            aimTrail = default;
            ViewUp = Finite(target) ? target : AcrossLook(Up, look, Heading, Pitch);
        }

        lastRollTarget = target;
        rollStarted = true;
    }

    // The bank share's offset at bank share 0 (degrees about the look line from baseUp, the camera's
    // up seen across it): minus the plane's bank against the horizon, faded by BankWeight. 0 where
    // it is not a number.
    private double BankLevel(Vector3D look, Vector3D baseUp)
    {
        var level = -BankWeight(look, baseUp, out var bank) * bank;
        return double.IsNaN(level) || double.IsInfinity(level) ? 0.0 : level;
    }

    // How far the bank share's offset trails aiming's change of it, per unit of the setting
    // (degrees), and how fast that shrinks. Each frame's change is let out with a critically damped
    // ease, (1 + k t) e^(-k t), which starts still and never turns back, so the picture's spin starts
    // and stops smoothly and never rolls back; a steady aim leaves it OffsetLookLag seconds behind.
    private struct AimTrail
    {
        public double Behind;
        private double shrink;

        public bool Finite => !double.IsNaN(Behind + shrink) && !double.IsInfinity(Behind + shrink);

        // One frame in which aiming moves the offset by moved.
        public void Step(double moved, float dt)
        {
            Behind += moved;
            if (Behind == 0.0 && shrink == 0.0)
                return;

            const double k = 2.0 / OffsetLookLag;
            var fade = Math.Exp(-k * dt);
            var push = shrink + k * Behind;
            Behind = (Behind + push * dt) * fade;
            shrink = (shrink - k * push * dt) * fade;
            if (Math.Abs(Behind) < 1e-9 && Math.Abs(shrink) < 1e-9)
                Behind = shrink = 0.0;
        }
    }

    // Review of PR #10, 2026-12-14: up seen across the look line Direction(heading, up, pitch), as a
    // unit vector. Within a hair of straight up or down that part of up is too short to hold a
    // direction: zero exactly, or pointing the wrong way once the float pitch rounds to 90 (the cosine
    // of 90 degrees in floats is a little below zero), which flipped the picture over. There the same
    // vector comes from the heading: up * cos - heading * sin.
    private static Vector3D AcrossLook(Vector3D up, Vector3D look, Vector3D heading, float pitch)
    {
        var across = up - look * Vector3D.Dot(up, look);
        if (across.LengthSquared() > 1e-12)
            return Vector3D.Normalize(across);

        var radians = MathHelper.ToRadians((double)pitch);
        across = up * Math.Cos(radians) - heading * Math.Sin(radians);
        return across.LengthSquared() > 1e-12 ? Vector3D.Normalize(across) : Vector3D.CalculatePerpendicularVector(look);
    }

    private static bool Finite(Vector3D v) =>
        !double.IsNaN(v.X + v.Y + v.Z) && !double.IsInfinity(v.X + v.Y + v.Z);

    // How much of the bank share applies: all of it with the look line and the bank clear of
    // straight up or down and of upside down, none at those, a smoothstep between. bank is the plane's
    // bank against the horizon about the look line, in degrees.
    private double BankWeight(Vector3D look, Vector3D baseUp, out double bank)
    {
        bank = 0.0;
        var steep = MathHelper.ToDegrees(Math.Asin(MathHelper.Clamp(Math.Abs(Vector3D.Dot(look, gravityUp)), 0.0, 1.0)));
        var weight = SteepFade((SteepLookFullDeg - steep) / (SteepLookFullDeg - SteepLookStartDeg));
        if (weight <= 0.0)
            return 0.0;

        // Steep looks returned above; the guard only keeps a bad gravity from making a NaN.
        var level = gravityUp - look * Vector3D.Dot(gravityUp, look);
        if (level.LengthSquared() < 1e-12)
            return 0.0;

        level = Vector3D.Normalize(level);
        bank = RollAngle(level, baseUp, look);
        return weight * Smoothstep((float)((BankFadeFullDeg - Math.Abs(bank)) / (BankFadeFullDeg - BankFadeStartDeg)));
    }

    // Owner, 2026-12-15: the steep-look fade is a smootherstep, whose second slope is zero at both
    // ends too. A smoothstep's jumps there stepped the picture's spin change by up to 26 degrees a
    // second between frames when a roll carried a held look across the fade at bank share 0.
    private static double SteepFade(double t)
    {
        t = t < 0.0 ? 0.0 : t > 1.0 ? 1.0 : t;
        return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
    }

    // One frame of roll lag. The camera starts behind its target by behind (degrees) and rolling at
    // rollSpeed, while the target rolls steadily at rate: the exact critically damped follow over
    // the frame. Its stiffness k trails a steady roll by steady = 2 * rate / k, which is rate * lag
    // for a slow roll and bends toward RollCapDeg for a fast one (see RollCapDeg).
    private void FollowRoll(double behind, double rate, float lag, float dt)
    {
        var size = Math.Abs(rate) * lag / RollCapDeg;
        var steady = size < 1e-6 ? rate * lag : Math.Sign(rate) * RollCapDeg * Math.Tanh(size);
        var k = size < 1e-6 ? 2.0 / lag : 2.0 * rate / steady;
        var e0 = behind - steady;
        var d0 = rate - rollSpeed;
        var fade = Math.Exp(-k * dt);
        var e1 = (e0 + (d0 + k * e0) * dt) * fade;
        var d1 = (d0 - k * (d0 + k * e0) * dt) * fade;
        lagAngle = steady + e1;
        rollSpeed = rate - d1;
    }

    // A setting eased through three smoothing stages of RollEaseStage seconds each. It never passes
    // its goal, and lands on it exactly once every stage is close.
    private struct Eased
    {
        public float Goal;
        private float first;
        private float second;
        public float Value;

        public void Step(float goal, float dt, bool snap)
        {
            Goal = goal;
            if (snap)
            {
                first = second = Value = goal;
                return;
            }

            if (Value == goal && first == goal && second == goal)
                return;

            var follow = 1f - (float)Math.Exp(-dt / RollEaseStage);
            first += (goal - first) * follow;
            second += (first - second) * follow;
            Value += (second - Value) * follow;
            if (Math.Abs(first - goal) < 1e-5f && Math.Abs(second - goal) < 1e-5f && Math.Abs(Value - goal) < 1e-5f)
                first = second = Value = goal;
        }
    }

    // The signed angle in degrees from a to b about axis, both seen across it.
    private static double RollAngle(Vector3D a, Vector3D b, Vector3D axis)
    {
        a -= axis * Vector3D.Dot(a, axis);
        b -= axis * Vector3D.Dot(b, axis);
        return MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(Vector3D.Cross(a, b), axis), Vector3D.Dot(a, b)));
    }

    // v turned by degrees about axis (a unit vector), right-handed as RollAngle measures.
    private static Vector3D Rotate(Vector3D v, Vector3D axis, double degrees)
    {
        if (degrees == 0.0)
            return v;

        var angle = MathHelper.ToRadians(degrees);
        var cos = Math.Cos(angle);
        return v * cos + Vector3D.Cross(axis, v) * Math.Sin(angle) + axis * (Vector3D.Dot(axis, v) * (1.0 - cos));
    }

    // Owner, 2026-12-14: in the plane camera the mouse steers by what is on screen. The axes mouse up
    // and down and left and right turn about: the steering right (SteeringHeading, CameraMath.
    // SteeringRight) and the camera's up, both turned by the picture's roll (bank share and roll lag)
    // about the plane's nose. Turned about the nose, not the look line, they stay at right angles to
    // it, so a pure mouse pitch or turn never asks for roll; the look line sits a few degrees off the
    // nose, so the nose's path on screen can lean off the mouse's by a fraction of a degree
    // (SteeringFeelTests). Without a picture roll they are exactly the axes before.
    public void SteeringAxes(MatrixD hull, out Vector3D right, out Vector3D up)
    {
        right = CameraMath.SteeringRight(SteeringHeading(hull), Up, Heading);
        up = Up;
        if (PictureRoll == 0.0)
            return;

        right = Rotate(right, hull.Forward, PictureRoll);
        up = Rotate(up, hull.Forward, PictureRoll);
    }

    // The heading the mouse's steering axes use: the level camera's target while it is on screen
    // alone, the ship's nose once the ship camera is, and during a loop turn the level camera's frozen
    // target turned with the blend and moved toward the nose by the ship camera's share, so the axes
    // turn with the view and don't flip.
    public Vector3D SteeringHeading(MatrixD hull)
    {
        if (onPlanet && Turning)
        {
            var share = Share(progress);
            return CameraMath.Flatten(Vector3D.TransformNormal(levelTarget, part) * (1f - share) + hull.Forward * share, Up, Heading);
        }

        return onPlanet && progress <= 0f ? LevelHeading(hull, Up, Heading) : CameraMath.Flatten(hull.Forward, Up, Heading);
    }

    // The level camera's target: the nose's direction across the ground, turning to the level line
    // through the plane's up and forward as the nose nears straight up or down (SteepNoseStartDeg).
    // Upside down or on a knife edge it stays the nose's direction.
    public static Vector3D LevelHeading(MatrixD hull, Vector3D up, Vector3D fallback)
    {
        var flat = CameraMath.Flatten(hull.Forward, up, fallback);
        var climb = Vector3D.Dot(hull.Forward, up);
        var nose = Math.Abs(MathHelper.ToDegrees(Math.Asin(MathHelper.Clamp(climb, -1.0, 1.0))));
        var weight = Smoothstep((float)((nose - SteepNoseStartDeg) / (SteepNoseFullDeg - SteepNoseStartDeg)));
        if (weight <= 0f)
            return flat;

        var upness = Vector3D.Dot(hull.Up, up);
        var tilt = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(upness, -1.0, 1.0)));
        var wing = MathHelper.ToDegrees(Math.Asin(MathHelper.Clamp(Math.Abs(Vector3D.Dot(hull.Right, up)), 0.0, 1.0)));
        weight *= Smoothstep((float)((LineFadedTiltDeg - tilt) / (LineFadedTiltDeg - 90.0)))
            * Smoothstep((float)((LineWingNoneDeg - wing) / (LineWingNoneDeg - LineWingFullDeg)));
        var line = CameraMath.Flatten(hull.Forward * upness - hull.Up * climb, up, flat);
        if (weight <= 0f)
            return flat;

        return CameraMath.Yaw(line, up, (1f - weight) * CameraMath.YawBetween(line, flat, up));
    }

    private Vector3D ModeUp(MatrixD hull) => onPlanet && progress < 1f ? gravityUp : hull.Up;

    // One camera: the level one on a planet, else the ship's.
    private void AimMain(in Input input, MatrixD hull, float dt)
    {
        Vector3D target;
        if (onPlanet && progress < 1f && !Easing)
        {
            target = LevelHeading(hull, Up, Heading);
            if (!ShipWanted)
            {
                levelTarget = target;
                FollowNose(CameraMath.PitchOf(hull.Forward, Up), dt);
            }
        }
        else
            target = CameraMath.Flatten(hull.Forward, Up, Heading);

        unaimedLook = CameraMath.Direction(Heading, Up, Pitch);
        unaimedHeading = Heading;
        unaimedPitch = Pitch;
        aimed = true;
        Aim(ref Heading, ref Pitch, Up, target, CameraMath.PitchOf(hull.Forward, Up), input, true, dt);
    }

    private void Turn(in Input input, MatrixD hull, float dt)
    {
        var full = 1f / CameraMath.ManeuverCutSeconds;
        var look = CameraMath.Direction(Heading, Up, Pitch);
        if (progress <= 0f)
        {
            // Into the loop: the level camera is the one on screen; the ship camera starts on the same view.
            var before = PlaceDrop(input.Settings);
            levelHeading = Heading;
            levelPitch = Pitch;
            shipHeading = CameraMath.Flatten(look, lastHull.Up, lastHull.Forward);
            shipPitch = CameraMath.PitchOf(look, lastHull.Up);
            Carry(before - PlaceDrop(input.Settings));
            speed = full;
            turn = rest = QuaternionD.Identity;
            twist = sweep = 0.0;
            // The roll to make, so the turn's length and curve are known from its first frame.
            Blend(hull, 0f);
            bigTurn = sweep > BigRollDeg;
        }
        else if (progress >= 1f)
        {
            // Out of the loop: the level camera starts on the ship camera's look less the pitch it
            // trails behind the plane. With that lag the look can pass straight down in a dive out of
            // a loop, and a camera on gravity's up would then face backwards: the blend would roll
            // the picture over.
            var before = PlaceDrop(input.Settings);
            shipHeading = Heading;
            shipPitch = Pitch;
            if (!input.FreeLook)
                look = CameraMath.Direction(Heading, Up, ShipChasePitch(input.Settings));
            levelHeading = CameraMath.Flatten(look, gravityUp, LevelHeading(hull, gravityUp, Heading));
            levelPitch = CameraMath.PitchOf(look, gravityUp);
            Carry(before - PlaceDrop(input.Settings));
            speed = -full;
            turn = rest = QuaternionD.Identity;
            twist = sweep = 0.0;
            Blend(hull, 1f);
            bigTurn = sweep > BigRollDeg;
        }
        else
        {
            // A turn out reverses for a new loop; a turn in always finishes, a reversed one included:
            // its speed keeps turning round until it is the turn in's whole speed. (Owner,
            // 2026-12-13: it stopped turning round once the speed crossed zero, so a second loop
            // started during the turn out of the first crawled at a fifteenth of the speed, part
            // blended, and the mouse's steering axes flipped.)
            var step = 2f * full / TurnReverseSeconds * dt;
            speed = MathHelper.Clamp((ShipWanted || speed > 0f ? full : -full) - speed, -step, step) + speed;
        }

        // A big turn takes BigTurnSeconds. Otherwise the share's smoothstep peaks at 1.5 times its
        // average speed, so the roll peaks at 1.5 * sweep over the turn's length: the turn stretches to
        // keep that at TurnRollDegPerSec.
        var stretch = bigTurn ? BigTurnSeconds / CameraMath.ManeuverCutSeconds
            : Math.Max(1.0, 1.5 * sweep * CameraMath.ManeuverCutSeconds / TurnRollDegPerSec);
        progress = MathHelper.Clamp(progress + speed / (float)stretch * dt, 0f, 1f);
        var share = Share(progress);

        // The level camera's targets stay frozen until the turn in has finished; on the way out it
        // follows the hull again.
        levelHeading = CameraMath.Flatten(levelHeading, gravityUp, Heading);
        if (!ShipWanted && speed <= 0f)
        {
            levelTarget = LevelHeading(hull, gravityUp, levelHeading);
            FollowNose(CameraMath.PitchOf(hull.Forward, gravityUp), dt);
        }
        else
            CoastNose(dt);

        Aim(ref levelHeading, ref levelPitch, gravityUp, levelTarget, levelNose, input, share < 0.5f, dt);

        shipHeading = CameraMath.CarryWithUp(shipHeading, lastHull.Up, hull.Up);
        shipPitch = Trail(shipPitch, hull, input, dt);
        Aim(ref shipHeading, ref shipPitch, hull.Up, hull.Forward, 0f, input, share >= 0.5f, dt);

        // Up and heading are set so the pitch is the blend of the two cameras' pitches, which the
        // orbit and its framing use.
        var view = Blend(hull, share);
        Pitch = levelPitch + (shipPitch - levelPitch) * share;
        var sin = Math.Sin(MathHelper.ToRadians(Pitch));
        var cos = Math.Cos(MathHelper.ToRadians(Pitch));
        Up = view.Up * cos + view.Forward * sin;
        Heading = view.Forward * cos - view.Up * sin;

        if (progress <= 0f)
        {
            speed = 0f;
            Heading = levelHeading;
            Pitch = levelPitch;
            Up = gravityUp;
        }
        else if (progress >= 1f)
        {
            speed = 0f;
            Heading = shipHeading;
            Pitch = shipPitch;
            Up = hull.Up;
        }
    }

    private void FollowNose(float nose, float dt)
    {
        levelNoseRate = noseFollowedLast && dt > 0f ? (nose - levelNose) / dt : 0f;
        levelNose = nose;
        noseFollowed = true;
    }

    // The frozen nose target keeps moving at its last rate, slowing at CameraMath.PitchChaseRate.
    private void CoastNose(float dt)
    {
        levelNose += levelNoseRate * dt;
        levelNoseRate *= (float)Math.Exp(-CameraMath.PitchChaseRate * dt);
    }

    // The pitch of the camera's orbit arm, with Look-up framing (CameraMath.FramedPitch).
    public float ArmPitch { get; private set; }

    // How far Look-up framing drops the arm below the view. Entering or leaving the loop view, each
    // camera's drop (the camera not on screen keeps its last pitch) is blended by the place's ease
    // (PlaceEaseSeconds), not by the blended pitch, which crossed the framing's ramp in a fraction of
    // the turn.
    private float PlaceDrop(Settings s)
    {
        if (!onPlanet || Easing)
            return Drop(Pitch, s);

        var level = Drop(progress <= 0f ? Pitch : levelPitch, s);
        var ship = Drop(progress >= 1f ? Pitch : shipPitch, s);
        return level + (ship - level) * Smoothstep(place);
    }

    private static float Drop(float pitch, Settings s) => pitch - CameraMath.FramedPitch(pitch, s.Framing, s.FramingBlend);

    private float CarryLeft => 1f - Smoothstep(carryAge / PlaceEaseSeconds);

    private void Carry(float jump)
    {
        carry = carry * CarryLeft + jump;
        carryAge = 0f;
    }

    // The direction the pivot is raised along: the camera's up, but entering or leaving the loop view
    // it eases from gravity's up to the ship's with the place (PlaceEaseSeconds). The blend is not
    // normalised, so over the top, where the two ups are opposite, the raise shrinks through zero
    // instead of flipping.
    public Vector3D PivotUp => !onPlanet || Easing ? Up : gravityUp + (lastHull.Up - gravityUp) * Smoothstep(place);

    // A camera on the ship's up is carried with the hull, so its pitch would be locked to it. While
    // it chases (not in free look), it trails the hull's pitch this frame (CameraMath.PitchTrail) and
    // the chase brings it back, as the level camera's pitch does. Its up, and so the roll, stays the
    // ship's. The trail slows into the look limits like free look does.
    private float Trail(float pitch, MatrixD hull, in Input input, float dt)
    {
        if (input.FreeLook)
            return pitch;

        var step = CameraMath.PitchTrail(CameraMath.NosePitchStep(lastHull, hull), dt);
        return CameraMath.SoftLook(pitch, -step, input.Settings.PitchMin, input.Settings.PitchMax);
    }

    // The pitch the ship camera chases: the nose is always level on the ship's own up.
    private float ShipChasePitch(Settings s) =>
        CameraMath.ClampPitch(CameraMath.SoftLimit(s.ChasePitch, s.PitchMin, s.PitchMax) + PitchOffset, s.PitchMin, s.PitchMax);

    private static MatrixD View(Vector3D heading, Vector3D up, float pitch)
    {
        var look = CameraMath.Direction(heading, up, pitch);
        return MatrixD.CreateWorld(Vector3D.Zero, look, AcrossLook(up, look, heading, pitch));
    }

    // The view share of the way from the level camera's to the ship camera's. The turn between them
    // is split into a roll about the level camera's line of sight and the rest, so the change of up in
    // a split-S rolls the picture instead of swinging it sideways (a roll about the plane's nose swung
    // it more: the nose itself turns with the pull). Both parts carry on from last frame's, so they
    // can pass 180 degrees (over the top of a loop) without flipping; when the rest nears a half turn
    // the roll has no clear size and keeps last frame's.
    private MatrixD Blend(MatrixD hull, float share)
    {
        var level = View(levelHeading, gravityUp, levelPitch);
        var ship = View(shipHeading, hull.Up, shipPitch);
        var whole = MatrixD.Transpose(level) * ship;
        turn = Continue(QuaternionD.CreateFromRotationMatrix(whole), turn);

        var axis = level.Forward;
        var along = turn.X * axis.X + turn.Y * axis.Y + turn.Z * axis.Z;
        var roll = 2.0 * Math.Atan2(along, turn.W);
        roll += MathHelper.TwoPi * Math.Round((twist - roll) / MathHelper.TwoPi);
        var clear = Smoothstep((float)((Math.Sqrt(turn.W * turn.W + along * along) - RollHeldCos) / (RollClearCos - RollHeldCos)));
        twist += (roll - twist) * clear;

        var rolled = MatrixD.CreateFromAxisAngle(axis, twist);
        rest = Continue(QuaternionD.CreateFromRotationMatrix(MatrixD.Transpose(rolled) * whole), rest);
        sweep = MathHelper.ToDegrees(Math.Abs(twist));

        part = MatrixD.CreateFromAxisAngle(axis, twist * share) * Part(rest, share);
        return level * part;
    }

    // q, or -q if that is nearer last frame's, so the turn it stands for changes smoothly.
    private static QuaternionD Continue(QuaternionD q, QuaternionD last)
    {
        q.Normalize();
        return q.W * last.W + q.X * last.X + q.Y * last.Y + q.Z * last.Z < 0.0 ? -q : q;
    }

    private static double Angle(QuaternionD q) => 2.0 * Math.Atan2(Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z), q.W);

    // share of a turn, measured the long way round when the turn has passed 180 degrees.
    private static MatrixD Part(QuaternionD turn, float share)
    {
        var sin = Math.Sqrt(turn.X * turn.X + turn.Y * turn.Y + turn.Z * turn.Z);
        if (sin < 1e-9)
            return MatrixD.Identity;

        return MatrixD.CreateFromAxisAngle(new Vector3D(turn.X, turn.Y, turn.Z) / sin, Angle(turn) * share);
    }

    // One frame of one camera: free look, or the chase of the hull (with any offset free look left).
    // The look limits slow the view into them (CameraMath.SoftLimit, SoftLook) and only stop it: a
    // view already past one after its up turned isn't pushed back, the chase brings it in.
    private void Aim(ref Vector3D heading, ref float pitch, Vector3D up, Vector3D hullHeading, float hullPitch,
        in Input input, bool keepOffsets, float dt)
    {
        var s = input.Settings;
        heading = CameraMath.Flatten(heading, up, heading);
        var chasePitch = CameraMath.SoftLimit(hullPitch + s.ChasePitch, s.PitchMin, s.PitchMax);
        var before = pitch;
        if (input.FreeLook)
        {
            pitch = CameraMath.SoftLook(pitch, input.Look.X, s.PitchMin, s.PitchMax);
            heading = CameraMath.Yaw(heading, up, input.Look.Y);
        }
        else
        {
            if (s.ReturnToCenter)
            {
                YawOffset = 0f;
                PitchOffset = 0f;
            }

            heading = CameraMath.ChaseHeading(heading, CameraMath.Yaw(hullHeading, up, YawOffset), up, dt);
            pitch = CameraMath.ChasePitch(pitch, CameraMath.ClampPitch(chasePitch + PitchOffset, s.PitchMin, s.PitchMax), dt);
        }

        pitch = MathHelper.Clamp(pitch, Math.Min(s.PitchMin, before), Math.Max(s.PitchMax, before));
        if (input.FreeLook && keepOffsets)
        {
            YawOffset = CameraMath.YawBetween(hullHeading, heading, up);
            PitchOffset = pitch - chasePitch;
        }
    }

    // The ship camera's share of the view at the turn's progress.
    private float Share(float t) => bigTurn ? BigShare(t) : Smoothstep(t);

    private static float BigShare(float t)
    {
        t = MathHelper.Clamp(t, 0f, 1f);
        var top = 1f / (1f - (BigEaseIn + BigEaseOut) / 2f);
        if (t < BigEaseIn)
            return top * BigEaseIn * Ramp(t / BigEaseIn);
        if (t > 1f - BigEaseOut)
            return 1f - top * BigEaseOut * Ramp((1f - t) / BigEaseOut);
        return top * (t - BigEaseIn / 2f);
    }

    // The way covered while the speed rises by a smoothstep: its integral from 0 to x.
    private static float Ramp(float x) => x * x * x * (1f - x / 2f);

    private static float Smoothstep(float t)
    {
        t = MathHelper.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
