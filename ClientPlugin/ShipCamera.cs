using System;
using System.Collections.Generic;
using System.IO;
using ClientPlugin.Settings;
using HarmonyLib;
using Havok;
using Sandbox.Engine.Physics;
using Sandbox.Engine.Platform.VideoMode;
using Sandbox.Engine.Utils;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Entities.Debris;
using Sandbox.Game.GameSystems;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.Localization;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace ClientPlugin;

// Drives MyThirdPersonSpectator while sitting in a cockpit in third person, on planets and in space.
// The cockpit stays the camera controller, so WeaponCore keeps its reticle and aiming.
internal static class ShipCamera
{
    private const float Dt = 1f / 60f;

    // MyInputExtensions.GetRotation scales the mouse by 0.075 and then the whole vector by 9.
    public const float MouseToIndicator = 0.075f * 9f;

    // MyCockpit.Rotate: head angle degrees per rotation indicator unit, times mouse sensitivity.
    private const float IndicatorToDegrees = 0.13f;

    private const float StartZoom = 3f;
    private const float CameraRadius = 0.4f;
    private const float MinDistance = 4f;
    private const float MaxDistance = 200f;
    // Owner, 2026-12-06: in space up is the cockpit's up, on planets gravity's up. Owner, 2026-12-07: a
    // hard cut between them, to gravity's up once gravity holds at or above PlanetGravity (g) for
    // CutHoldSeconds, back to the cockpit's once it holds at or below SpaceGravity.
    private const float SpaceGravity = 0.05f;
    private const float PlanetGravity = 0.25f;
    private const float CutHoldSeconds = 0.5f;
    private const int GroupRefreshTicks = 60;
    // Cockpit tags are read this often (and on sitting): a live edit applies within a second.
    private const int TagPollTicks = 60;
    private const int NoteMs = 3000;

    // Private fields of MyThirdPersonSpectator. Kept in their own class: if a game update renames one,
    // only this class fails to load, and the Update patch turns the camera off instead of crashing.
    private static class Fields
    {
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> PositionSafe = AccessTools.FieldRefAccess<MyThirdPersonSpectator, Vector3D>("m_positionSafe");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> Position = AccessTools.FieldRefAccess<MyThirdPersonSpectator, Vector3D>("m_position");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> DesiredPosition = AccessTools.FieldRefAccess<MyThirdPersonSpectator, Vector3D>("m_desiredPosition");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> Target = AccessTools.FieldRefAccess<MyThirdPersonSpectator, Vector3D>("m_target");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> LastTarget = AccessTools.FieldRefAccess<MyThirdPersonSpectator, Vector3D>("m_lastTarget");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, MatrixD> TargetOrientation = AccessTools.FieldRefAccess<MyThirdPersonSpectator, MatrixD>("m_targetOrientation");
        public static readonly AccessTools.FieldRef<MyThirdPersonSpectator, bool> DisableSpring = AccessTools.FieldRefAccess<MyThirdPersonSpectator, bool>("m_disableSpringThisFrame");
    }


    private static readonly List<MyCubeGrid> groupGrids = new List<MyCubeGrid>();
    private static readonly List<MyCubeGrid> attachedGrids = new List<MyCubeGrid>();
    private static readonly List<MyPhysics.HitInfo> hits = new List<MyPhysics.HitInfo>(16);

    private static MyCockpit cockpit;
    private static MyCubeGrid grid;
    private static int lastFrame;
    private static int nextGroupRefresh;
    // The aim (CameraRig); heading, up and pitch are its view this frame.
    private static readonly CameraRig rig = new CameraRig();
    private static Vector3D heading;
    private static Vector3D up;
    private static float pitch;
    private static double ownRadius;
    // The measured shape, smoothed (CameraMath.SmoothShape) so wheel chatter doesn't shake the camera.
    private static CameraMath.Smoothed shapeSize, shapeHeight, shapeHalfLength, shapeHalfWidth;
    private static bool underground;
    private static CameraMath.UpLatch upLatch;
    private static float zoom = StartZoom;
    // The plane camera's speed pull-back, as a share of the distance (CameraMath.StepPullBack).
    private static CameraMath.Smoothed pullBack;
    private static Vector3D lagged;
    private static Vector2 pendingLook;
    // The plane camera's share of the framing (CameraTypes.StepShare), and this frame's framing.
    private static float planeShare;
    private static CameraTypes.Framing framing;
    private static HkShape sphere;
    private static bool hasSphere;
    // Cockpit tags (CockpitTags): the seat's, and the flying cockpit's for a seat without its own.
    private static readonly TagReader seatTags = new TagReader();
    private static readonly TagReader mainTags = new TagReader();
    private static readonly BadKeyNotes badKeyNotes = new BadKeyNotes();
    private static CockpitTags.Tags tags;
    private static bool tagsFromMain;
    private static int nextTagPoll;
    // This frame's camera settings: the player's with the tags on top.
    private static CameraValues values;

    private static Config Config => Config.Current;

    // True while this camera drives the view for the given controller. Every patch checks it, so in
    // vanilla mode, first person and spectator (the camera controller is then the spectator, not the
    // cockpit) the plugin changes nothing.
    public static bool IsDriving(MyShipController controller) =>
        cockpit != null
        && controller == cockpit
        && MySession.Static?.CameraController == cockpit
        && !cockpit.IsInFirstPersonView
        && Mode != MouseMode.Vanilla;

    public static void AddLook(Vector2 rotationIndicator) => pendingLook += rotationIndicator;

    // A mod's view turn in the seat (ModViewTurn), and whether one is holding the free look now.
    private static ModViewTurn modViewTurn;

    public static bool ModTurnsView => modViewTurn.Active(MySession.Static.GameplayFrameCounter);

    public static void Steered(Vector2 before, Vector2 after) => modViewTurn.Steered(before, after);

    // A view turn of the driven cockpit: the game's own look-around, or a mod's.
    public static void TurnView(MyShipController controller, Vector2 rotationIndicator) =>
        AddLook(modViewTurn.Turn(rotationIndicator, MyInput.Static.IsLookAround() || controller.PrimaryLookaround,
            MySession.Static.GameplayFrameCounter));

    // True when this controller is the one flying its grid.
    public static bool IsFlying(MyShipController controller) =>
        controller.CubeGrid?.GridSystems?.ControlSystem?.GetShipController()?.ControllableEntity == controller;

    // True while a working gyro on the controller's grid has override on: a script or mod is steering
    // through the gyros (flight assists do) and reads the cockpit's input in the hull's own axes
    // (owner, 2026-12-13: compatibility with flight-assist scripts). Runs on every steering update:
    // the HashSet's struct enumerator allocates nothing. Override is synced to clients (MyGyro).
    public static bool GyrosOverridden(MyShipController controller)
    {
        var gyros = controller.CubeGrid?.GridSystems?.GyroSystem?.Gyros;
        if (gyros == null)
            return false;

        foreach (var gyro in gyros)
        {
            if (gyro.GyroOverride && gyro.IsWorking)
                return true;
        }

        return false;
    }

    // Bank hold for camera-relative steering (CameraMath.BankHoldTurn, BankHoldState).
    private static CameraMath.BankHoldState bankHold;

    public static bool BankHoldPending => bankHold.Pending;

    public static void ForgetBank() => bankHold.Start = null;

    // Adds the bank hold to this frame's steering input. steering is true while the mouse steers;
    // keysUsed is true while Q/E or key or gamepad steering is in. Only while the camera holds
    // gravity's up and isn't turning between ups: in a loop or in space the camera's up is the ship's.
    public static void HoldBank(bool steering, bool keysUsed, ref Vector2 rotation, ref float roll)
    {
        var physics = cockpit.CubeGrid.Physics;
        if (!bankHold.Step(MySession.Static.GameplayFrameCounter, steering, keysUsed, Dt) || !rig.Level || physics == null)
        {
            bankHold.Start = null;
            return;
        }

        var hull = cockpit.WorldMatrix;
        var bank = CameraMath.Bank(hull.Right, up);
        if (bankHold.Start == null)
            bankHold.Start = bank;

        var turn = CameraMath.BankHoldTurn(hull.Right, up, physics.AngularVelocity, bank - bankHold.Start.Value, FullAcceleration(cockpit.CubeGrid));
        CameraMath.AddTurn(turn, hull.Right, hull.Up, hull.Backward, !steering, ref rotation, ref roll);
    }

    // The angular acceleration the gyros give at full input, as MyGridGyroSystem.UpdateGyros works it
    // out (gyros under override don't count, as there).
    private static double FullAcceleration(MyCubeGrid grid)
    {
        var gyros = grid.GridSystems?.GyroSystem?.Gyros;
        if (gyros == null)
            return 0.0;

        var force = 0.0;
        foreach (var gyro in gyros)
        {
            if (gyro.IsWorking && !gyro.GyroOverride)
                force += gyro.MaxGyroForce;
        }

        var inertia = MyGridPhysicalGroupData.GetGroupSharedProperties(grid).InertiaTensor;
        return CameraMath.FullAcceleration(force, Math.Max(Math.Max(inertia.M11, inertia.M22), inertia.M33));
    }

    // Owner, 2026-12-06: a seat that isn't flying the grid (passenger seat, a second cockpit) uses
    // mouse on camera, since its mouse can't fly the ship; the saved mode is kept for the pilot.
    public static MouseMode Mode =>
        cockpit != null ? MouseModes.Effective(Config.Mode, IsFlying(cockpit)) : Config.Mode;

    // The one place the camera type is chosen: the saved setting, or a cockpit tag.
    private static bool PlaneCamera => CameraTypes.Known(values.Type) == CameraType.Plane;

    public static void AddZoom(int wheelDelta)
    {
        var current = Values();
        zoom = CameraMath.Zoom(zoom, wheelDelta, current.ZoomMin, current.ZoomMax);
    }

    // The player's camera settings with the tags in use on top (CockpitTags.Apply).
    private static CameraValues Values() => CockpitTags.Apply(PlayerValues(), tags, Config.UseCockpitTags);

    // The player's own saved camera settings, without any tag.
    private static CameraValues PlayerValues() => new CameraValues
    {
        Type = Config.CameraType,
        InvertedView = Config.InvertedView,
        NoseUp = Config.InvertedNoseUp,
        NoseDown = Config.InvertedNoseDown,
        ZoomMin = Config.ZoomMin,
        ZoomMax = Config.ZoomMax,
        PositionLag = Config.PositionLag,
        PitchMin = Config.PitchMin,
        PitchMax = Config.PitchMax,
        RollLag = Config.PlaneRollLag,
        BankShare = Config.PlaneBankShare,
        PullBack = Config.PlanePullBack,
    };

    // Owner, 2026-12-14: the settings button. Writes the player's own settings (never the tags in use,
    // which would copy a cockpit's tags onto itself) into the Custom Data of the seat they sit in,
    // through the setter the terminal's Custom Data window uses, which syncs to the server. It writes
    // only when the terminal would let the player change the block (CockpitTags.Save).
    // Owner, 2026-12-14: when it can't write (not seated, no access, Custom Data full) it copies the
    // section to the clipboard instead, to paste into a cockpit's Custom Data later.
    public static void SaveSettingsToCockpit()
    {
        var seat = MySession.Static?.ControlledEntity as MyCockpit;
        var seated = seat != null && !seat.Closed;
        var mayChange = seated && seat.CanLocalPlayerChangeValue();
        string text = null;
        var result = mayChange ? CockpitTags.Write(seat.CustomData, PlayerValues(), out text) : CockpitTags.WriteResult.Unchanged;
        switch (CockpitTags.Save(seated, mayChange, result))
        {
            case CockpitTags.SaveOutcome.CopyNotSeated:
                CopyInstead("Rover Camera: settings copied to the clipboard, paste them into a cockpit's Custom Data", false);
                return;
            case CockpitTags.SaveOutcome.CopyRefused:
                CopyInstead("Rover Camera: you can't edit this cockpit's Custom Data, so the settings were copied to the clipboard", true);
                return;
            case CockpitTags.SaveOutcome.CopyTooLong:
                CopyInstead("Rover Camera: this cockpit's Custom Data is too full, so the settings were copied to the clipboard", true);
                return;
            case CockpitTags.SaveOutcome.Write:
                seat.CustomData = text;
                break;
        }

        MyAPIGateway.Utilities.ShowNotification(Config.UseCockpitTags
            ? "Rover Camera: settings saved to this cockpit"
            : "Rover Camera: settings saved to this cockpit; cockpit tags are switched off in Settings", NoteMs);
    }

    // The game's own clipboard call (the text boxes' copy uses it): it sets the clipboard from its own
    // STA thread, as Windows requires, and waits for it.
    private static void CopyInstead(string note, bool refused)
    {
        MyClipboardHelper.SetClipboard(CockpitTags.ClipboardText(PlayerValues()));
        MyAPIGateway.Utilities?.ShowNotification(note, refused ? NoteMs * 2 : NoteMs, refused ? MyFontEnum.Red : MyFontEnum.White);
    }

    // Replaces MyThirdPersonSpectator.Update; returns false to let vanilla run.
    public static bool Tick(MyThirdPersonSpectator spectator)
    {
        var controlled = FindCockpit(out var gravity);
        if (controlled == null)
        {
            if (cockpit != null)
                Release(spectator);
            return false;
        }

        // The key is read here, before the vanilla check, so it can also switch out of vanilla.
        HandleSwitchKey(controlled);
        if (Config.Mode == MouseMode.Vanilla)
        {
            if (cockpit != null)
                Release(spectator);
            return false;
        }

        var frame = MySession.Static.GameplayFrameCounter;
        var take = controlled != cockpit;
        var snap = take || frame - lastFrame > 1;
        PollTags(controlled, take, frame);
        values = Values();
        var plane = PlaneCamera;
        planeShare = CameraTypes.StepShare(planeShare, plane, Dt, snap);
        // Review of PR #10, 2026-12-14: a live tag edit or Use cockpit tags switched on can narrow the
        // zoom range while seated; the zoom follows at once, as when sitting.
        zoom = MathHelper.Clamp(zoom, values.ZoomMin, values.ZoomMax);
        framing = CameraTypes.Mix(new CameraTypes.Framing { PivotLevel = Config.PivotLevel, ChasePitch = Config.ChasePitch, LookUpFraming = Config.LookUpFraming },
            CameraTypes.PlaneFraming(Config.PlanePivotLevel, Config.PlaneChasePitch), planeShare);
        rig.Step(Input(controlled, gravity, snap, take, plane), Dt);
        pendingLook = Vector2.Zero;
        if (take)
            Take(controlled);
        lastFrame = frame;
        heading = rig.Heading;
        up = rig.Up;
        pitch = rig.Pitch;

        // A split or merge moves the cockpit to another grid, and its shape starts afresh.
        var regroup = grid != controlled.CubeGrid;
        if (regroup)
        {
            grid = controlled.CubeGrid;
            nextGroupRefresh = 0;
        }

        Place(spectator, up, snap, snap || regroup);
        return true;
    }

    private static MyCockpit FindCockpit(out Vector3 gravity)
    {
        gravity = Vector3.Zero;
        var session = MySession.Static;
        if (!Config.Enabled || session == null)
            return null;
        if (!(session.ControlledEntity is MyCockpit controlled) || session.CameraController != controlled)
            return null;
        if (controlled.Closed || controlled.IsInFirstPersonView || controlled.CubeGrid?.Physics == null)
            return null;

        gravity = MyGravityProviderSystem.CalculateNaturalGravityInPoint(controlled.CubeGrid.PositionComp.WorldAABB.Center);
        return controlled;
    }

    // This frame's input for the rig. Gravity's up on planets, the cockpit's up in space, with a hard
    // cut between (CameraMath.UpLatch); on planets in free look on Alt, also the cockpit's up through
    // a loop (CameraRig). Mouse on camera keeps gravity's up, since its heading never follows the hull.
    // The plane camera keeps the cockpit's up everywhere (CameraRig.Settings.Plane).
    private static CameraRig.Input Input(MyCockpit controlled, Vector3 gravity, bool fresh, bool take, bool plane)
    {
        var strength = gravity.Length();
        var gravityG = strength / MyGravityProviderSystem.G;
        if (fresh)
            upLatch = CameraMath.FreshLatch(gravityG, SpaceGravity, PlanetGravity);
        else
            CameraMath.UpdateLatch(ref upLatch, gravityG, SpaceGravity, PlanetGravity, Dt, CutHoldSeconds);

        var hull = controlled.WorldMatrix;
        var onPlanet = upLatch.Gravity && strength > 1e-4f;
        var mode = MouseModes.Effective(Config.Mode, IsFlying(controlled));
        var degrees = MyInput.Static.GetMouseSensitivity() * IndicatorToDegrees;
        return new CameraRig.Input
        {
            Hull = hull,
            OnPlanet = onPlanet,
            GravityUp = onPlanet ? (Vector3D)(-gravity / strength) : hull.Up,
            Chasing = mode == MouseMode.FreeLookOnAlt,
            FreeLook = MouseModes.FreeLook(mode, MyInput.Static.IsLookAround(), ModTurnsView),
            Look = new Vector2(-pendingLook.X * degrees, -pendingLook.Y * degrees),
            Settings = new CameraRig.Settings
            {
                PitchMin = values.PitchMin,
                PitchMax = values.PitchMax,
                ChasePitch = framing.ChasePitch,
                ReturnToCenter = Config.ReturnToCenter,
                Framing = framing.LookUpFraming,
                FramingBlend = Config.LookUpBlend,
                LevelOnly = !values.InvertedView,
                NoseUpDeg = values.NoseUp,
                NoseDownDeg = values.NoseDown,
                Plane = plane,
                RollLag = values.RollLag,
                CalmBank = CameraTypes.CalmBank(values.BankShare),
            },
            Fresh = fresh,
            Take = take,
        };
    }

    // The HUD's artificial horizon reads the cockpit's orientation: its tilt from Right and Up, its
    // height from Forward. While this camera drives, the tilt comes from the camera, so the line lies
    // level like the real horizon (owner, 2026-12-06: it rolled opposite to the vehicle), and the height
    // stays the hull's, so the line moves with the vehicle's pitch from the ship's crosshair exactly as
    // vanilla's does (owner, 2026-12-07). Applies only while IsDriving: in first person vanilla skips
    // MyThirdPersonSpectator.Update (MySession.Update), so Release never runs and cockpit stays set
    // (Viktor Ferenczi's PluginHub review, 2026-12-07).
    public static MatrixD HorizonMatrix(MyEntity entity)
    {
        if (entity != cockpit || !IsDriving(cockpit) || MySector.MainCamera == null)
            return entity.WorldMatrix;

        return CameraMath.HorizonMatrix(MySector.MainCamera.WorldMatrix, cockpit.WorldMatrix.Forward);
    }

    // The ship-up marker: a short label under the HUD's altitude readout, below the crosshair, while
    // the camera rides the ship's up for a loop (CameraMath.ShipUpIndicatorAlpha). Space, where the
    // camera always uses the ship's up, never shows it. It draws when the HUD screen's Draw finishes,
    // in the same HUD draw as the horizon (HorizonFrame says whether the horizon ran).
    private static readonly HorizonFrame horizonFrame = new HorizonFrame();

    public static void MarkHorizonDrawn() => horizonFrame.Mark();

    private static readonly Color ShipUpColor = new Color(255, 176, 0);
    // Vanilla's HUD text scale (MyGuiScreenHudSpace), and the label's drop below the crosshair: the
    // altitude readout sits 0.03 below it.
    private const float ShipUpTextScale = 0.8f;
    private const float ShipUpLabelDrop = 0.06f;

    public static void DrawShipUpIndicator()
    {
        if (!horizonFrame.Take())
            return;

        if (!(MySession.Static?.ControlledEntity is MyCockpit controlled) || controlled != cockpit || !IsDriving(cockpit))
            return;

        var alpha = rig.ShipShare;
        var crosshair = MyHud.Crosshair;
        if (alpha <= 0.01f || crosshair == null)
            return;

        // Placed as DrawArtificialHorizonAndAltitude places the altitude readout.
        var full = MyGuiManager.GetFullscreenRectangle();
        var safe = MyGuiManager.GetSafeFullscreenRectangle();
        var hud = MyGuiManager.GetHudSize();
        // Review of PR #10, 2026-12-14: a window with no size (minimised) has nothing to divide by.
        if (safe.Width <= 0 || safe.Height <= 0 || hud.X <= 0f || hud.Y <= 0f)
            return;

        var position = new Vector2(crosshair.Position.X * (full.Width / safe.Width) / hud.X,
            crosshair.Position.Y * (full.Height / safe.Height) / hud.Y + ShipUpLabelDrop);
        if (MyVideoSettingsManager.IsTripleHead())
            position.X--;

        MyGuiManager.DrawString("White", CameraMath.ShipUpLabel, position, ShipUpTextScale * MyLanguage.Instance.LanguageTextScale,
            ShipUpColor * alpha, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER, useFullClientArea: true);
    }

    // Drops every grid reference, so a closed world's grids aren't kept alive after it unloads, and
    // the state of the last seat. Review of PR #10, 2026-12-14: the collision sphere is released here,
    // with the world, not when the plugin is disposed: the game shuts Havok down before it disposes
    // plugins (MySandboxGame.EndLoop, then Dispose), and the next world makes a new one.
    public static void Reset()
    {
        cockpit = null;
        grid = null;
        groupGrids.Clear();
        attachedGrids.Clear();
        seatTags.Clear();
        mainTags.Clear();
        badKeyNotes.Clear();
        hits.Clear();
        tags = default;
        tagsFromMain = false;
        pendingLook = Vector2.Zero;
        modViewTurn = default;
        bankHold.Forget();
        if (hasSphere)
        {
            hasSphere = false;
            sphere.RemoveReference();
        }
    }

    // Reads the tags in use: the seat's when its Custom Data has the section, else those of the
    // cockpit flying the grid (or its Main Cockpit), so one tagged main cockpit covers the whole
    // vehicle. Every TagPollTicks and on sitting. The game stores a new string on every edit, so
    // unchanged text costs one reference check and allocates nothing. Remote control isn't driven,
    // so it is never read.
    private static void PollTags(MyCockpit controlled, bool sitting, int frame)
    {
        if (!sitting && frame < nextTagPoll)
            return;

        nextTagPoll = frame + TagPollTicks;
        if (!Config.UseCockpitTags)
        {
            tags = default;
            tagsFromMain = false;
            return;
        }

        var before = tags;
        var beforeMain = tagsFromMain;
        Read(seatTags, controlled);
        tagsFromMain = false;
        if (!seatTags.Tags.Found && MainCockpit(controlled) is MyCockpit main && main != controlled && !main.Closed)
        {
            Read(mainTags, main);
            tagsFromMain = true;
        }

        tags = CockpitTags.Choose(seatTags.Tags, tagsFromMain, mainTags.Tags);

        if (CockpitTags.ShowNote(before, beforeMain, tags, tagsFromMain, sitting))
            MyAPIGateway.Utilities.ShowNotification(CockpitTags.Note(tags, tagsFromMain), NoteMs);
    }

    // The cockpit flying the seat's grid; with nobody flying it (a passenger alone), the grid's Main
    // Cockpit, since the game lists only occupied cockpits as flying.
    private static MyCockpit MainCockpit(MyCockpit seat) =>
        seat.CubeGrid?.GridSystems?.ControlSystem?.GetShipController()?.ControllableEntity as MyCockpit
        ?? seat.CubeGrid?.MainCockpit as MyCockpit;

    // Reads one block's tags; on new text with a key not understood, one note per block and text.
    private static void Read(TagReader reader, MyCockpit block)
    {
        if (reader.Read(block.EntityId, block.CustomData) && reader.Tags.BadKey != null && badKeyNotes.ShouldWarn(block.EntityId, reader.Text))
            MyAPIGateway.Utilities.ShowNotification(CockpitTags.BadKeyNote(reader.Tags.BadKey), NoteMs, MyFontEnum.Red);
    }

    private static void Take(MyCockpit controlled)
    {
        cockpit = controlled;
        grid = controlled.CubeGrid;
        nextGroupRefresh = 0;
        zoom = MathHelper.Clamp(zoom, values.ZoomMin, values.ZoomMax);
        modViewTurn = default;
        bankHold.Forget();
    }

    // Hands the camera back to vanilla without a jump of its target.
    private static void Release(MyThirdPersonSpectator spectator)
    {
        if (!cockpit.Closed)
        {
            var head = cockpit.GetHeadMatrix(true).Translation;
            Fields.Target(spectator) = head;
            Fields.LastTarget(spectator) = head;
        }

        Fields.DisableSpring(spectator) = true;
        cockpit = null;
        grid = null;
        groupGrids.Clear();
        attachedGrids.Clear();
        tagsFromMain = false;
        pendingLook = Vector2.Zero;
        modViewTurn = default;
        bankHold.Forget();
    }

    // Cycles free look on Alt, mouse on camera, vanilla (MouseModes.Next).
    private static void HandleSwitchKey(MyCockpit controlled)
    {
        if (!Config.SwitchKey.HasPressed(MyInput.Static) || !(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay))
            return;

        var flying = IsFlying(controlled);
        Config.Mode = MouseModes.Next(Config.Mode, flying);
        rig.YawOffset = 0f;
        rig.PitchOffset = 0f;
        SaveConfig();
        var label = MouseModes.Label(MouseModes.Effective(Config.Mode, flying));
        MyAPIGateway.Utilities.ShowNotification(flying ? "Rover Camera: " + label : "Rover Camera: passenger seat, " + label, 1500);
    }

    private static bool saveFailureNoted;

    // Review of PR #10, 2026-12-14: saving the settings file fails while another program holds it
    // (antivirus, cloud sync, an editor). Inside the camera's patch the error turned the camera off
    // until a restart; now it is logged, noted once, and the change holds for this session.
    public static void SaveConfig()
    {
        try
        {
            ConfigStorage.Save(Config);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            MyLog.Default.Warning($"{Plugin.Name}: could not save the settings file: {e.Message}");
            if (saveFailureNoted)
                return;

            saveFailureNoted = true;
            MyAPIGateway.Utilities?.ShowNotification("Rover Camera: couldn't save the settings file, the change holds until you restart", NoteMs * 2, MyFontEnum.Red);
        }
    }

    private static void Place(MyThirdPersonSpectator spectator, Vector3D up, bool snap, bool newShape)
    {
        var hull = cockpit.WorldMatrix;
        var lengthAxis = CameraMath.Flatten(hull.Forward, up, -hull.Up);
        var widthAxis = Vector3D.Cross(lengthAxis, up);
        Measure(hull, out var centerOfMass, out var height, out var size, out var halfLength, out var halfWidth);
        // Numbers in the vehicle's own axes: smoothing them adds no lag to following it.
        height = CameraMath.SmoothShape(ref shapeHeight, height, Dt, newShape);
        size = CameraMath.SmoothShape(ref shapeSize, size, Dt, newShape);
        halfLength = CameraMath.SmoothShape(ref shapeHalfLength, halfLength, Dt, newShape);
        halfWidth = CameraMath.SmoothShape(ref shapeHalfWidth, halfWidth, Dt, newShape);
        // Raised along the rig's pivot up, which eases between ups apart from the view (CameraRig.PlaceEaseSeconds).
        var pivotUp = rig.PivotUp;
        var top = Vector3D.Dot(centerOfMass, pivotUp) + height;
        // Ellipse orbit shaped by the grid, scaled so its long end matches the circle (shape 0%):
        // only the sides of a long ship come in.
        var scale = size / Math.Max(Math.Max(halfLength, halfWidth), 0.5);
        size = CameraMath.EllipseRadius(heading, lengthAxis, widthAxis, halfLength * scale, halfWidth * scale, Config.EllipseShape / 100f);
        // The pivot sits above the hull; a cast from the cockpit head (vanilla's cast origin) keeps it
        // under any ceiling, so the arm never starts on the far side of a roof.
        var pivot = Collide(cockpit.GetHeadMatrix(true).Translation, CameraMath.Pivot(centerOfMass, pivotUp, top, framing.PivotLevel / 100f));
        underground = IsUnderground(pivot);
        var distance = MathHelper.Clamp(size * zoom, MinDistance, MaxDistance);
        // Speed pull-back: the plane camera only, on top of the zoom (past Farthest zoom, up to 1.5
        // times the zoom's distance and CameraMath.PullBackMaxMetres). The floor pitch, the raise and the cast below all use
        // the larger distance. Speed in the world's frame (SE's planets don't move).
        var pullTarget = PlaneCamera ? CameraMath.PullBackTarget(grid.Physics.LinearVelocity.Length(), TopSpeed(), values.PullBack) : 0.0;
        pullTarget = CameraMath.RoomForPullBack(pullTarget, distance, CameraMath.PullBackMaxMetres);
        distance = CameraMath.PulledBack(distance, CameraMath.StepPullBack(ref pullBack, pullTarget, Dt, snap), CameraMath.PullBackMaxMetres);
        var look = CameraMath.Direction(heading, up, pitch);
        var floorPitch = FloorPitch(pivot, distance);
        var orbit = CameraMath.Direction(heading, up, CameraMath.OrbitPitch(rig.ArmPitch, floorPitch, Config.LookUpBlend));
        var desired = pivot - orbit * distance;

        // The lag runs in the grid's moving frame, so the camera never trails a fast ship.
        if (snap)
            lagged = desired;
        else
            lagged = Vector3D.Lerp(lagged + grid.Physics.LinearVelocity * Dt, desired, CameraMath.Follow(Dt, values.PositionLag));

        // Raise first, then collide: the raise uses the generated terrain height (no dug voxels), so
        // only the cast may have the last word on where the camera can be.
        var position = Collide(pivot, AboveGround(lagged));

        // The picture's up, rolled by roll lag and bank share in the plane camera (CameraRig.Roll).
        Fields.TargetOrientation(spectator) = MatrixD.CreateWorld(Vector3D.Zero, look, rig.ViewUp);
        Fields.Target(spectator) = position + look * distance;
        Fields.LastTarget(spectator) = Fields.Target(spectator);
        Fields.PositionSafe(spectator) = position;
        Fields.Position(spectator) = position;
        Fields.DesiredPosition(spectator) = position;

        // Vanilla's "no room" timer would force the cockpit to first person.
        spectator.ResetInternalTimers();
    }

    // Centre of mass and bounding radius of the grid and its subgrids, plus the roof height, half
    // length and half width out from the centre of mass. Owner, 2026-12-06: these are measured in the
    // cockpit's own axes, so rolling a wide plane or pitching a long ship doesn't move the pivot or
    // the orbit (measured along gravity, a rolled wing's tip became the roof).
    private static void Measure(MatrixD hull, out Vector3D centerOfMass,
        out double height, out double size, out double halfLength, out double halfWidth)
    {
        var up = hull.Up;
        var lengthAxis = hull.Forward;
        var widthAxis = hull.Right;
        if (MySession.Static.GameplayFrameCounter >= nextGroupRefresh || groupGrids.Count == 0)
        {
            nextGroupRefresh = MySession.Static.GameplayFrameCounter + GroupRefreshTicks;
            groupGrids.Clear();
            MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid, groupGrids);

            // Connectors and landing gear link grids in the physical group, not the mechanical one.
            // The dynamic group skips links to static grids, so ships docked at the same station
            // aren't chained into yours.
            attachedGrids.Clear();
            MyCubeGridGroups.Static.PhysicalDynamic.GetGroupNodes(grid, attachedGrids);
        }

        var reference = grid.PositionComp.WorldAABB.Center;
        var weighted = Vector3D.Zero;
        var mass = 0.0;
        var top = double.MinValue;
        size = 0.0;
        double minLength = double.MaxValue, maxLength = double.MinValue, minWidth = double.MaxValue, maxWidth = double.MinValue;
        foreach (var member in groupGrids)
        {
            if (member.Closed)
                continue;

            var world = member.WorldMatrix;
            var box = member.PositionComp.LocalAABB;
            var center = Vector3D.Transform((Vector3D)box.Center, ref world);
            top = Math.Max(top, CameraMath.TopAlong(up, center, world.Right, world.Up, world.Backward, box.HalfExtents));
            size = Math.Max(size, Vector3D.Distance(center, reference) + box.HalfExtents.Length());

            var along = Vector3D.Dot(center, lengthAxis);
            var span = CameraMath.HalfSpanAlong(lengthAxis, world.Right, world.Up, world.Backward, box.HalfExtents);
            minLength = Math.Min(minLength, along - span);
            maxLength = Math.Max(maxLength, along + span);
            along = Vector3D.Dot(center, widthAxis);
            span = CameraMath.HalfSpanAlong(widthAxis, world.Right, world.Up, world.Backward, box.HalfExtents);
            minWidth = Math.Min(minWidth, along - span);
            maxWidth = Math.Max(maxWidth, along + span);

            var physics = member.Physics;
            if (physics != null && physics.Mass > 0f)
            {
                weighted += physics.CenterOfMassWorld * physics.Mass;
                mass += physics.Mass;
            }
        }

        centerOfMass = mass > 0.0 ? weighted / mass : reference;
        ownRadius = size;
        if (top == double.MinValue)
        {
            height = 0.0;
            halfLength = halfWidth = size;
            return;
        }

        height = top - Vector3D.Dot(centerOfMass, up);
        var c = Vector3D.Dot(centerOfMass, lengthAxis);
        halfLength = Math.Max(maxLength - c, c - minLength);
        c = Vector3D.Dot(centerOfMass, widthAxis);
        halfWidth = Math.Max(maxWidth - c, c - minWidth);
    }

    // Other grids and rock shorten the camera arm, as in vanilla. A sphere keeps the near plane out of walls.
    private static Vector3D Collide(Vector3D from, Vector3D to)
    {
        if (!hasSphere)
        {
            sphere = new HkSphereShape(CameraRadius);
            hasSphere = true;
        }

        var direction = to - from;
        if (direction.LengthSquared() < 1e-4)
            return to;

        var transform = MatrixD.CreateTranslation(from);
        var filter = HkGroupFilter.CalcFilterInfo(0, grid.Physics.HavokCollisionSystemID, 1, 1);
        hits.Clear();
        MyPhysics.CastShapeReturnContactBodyDatas(to, sphere, ref transform, filter, 0f, hits);

        var fraction = 1f;
        foreach (var hit in hits)
        {
            if (Vector3.Dot(hit.HkHitInfo.Normal, direction) > 0.0 || IsIgnored(hit.HkHitInfo.GetHitEntity() as MyEntity))
                continue;
            fraction = Math.Min(fraction, hit.HkHitInfo.HitFraction);
        }

        hits.Clear();
        return Vector3D.Lerp(from, to, fraction);
    }

    private static bool IsIgnored(MyEntity entity)
    {
        if (entity == null || entity is MyCharacter || entity is MyFloatingObject || entity is MyDebrisBase || entity is MySafeZone)
            return true;
        // Owner, 2026-12-06: the camera passes through grids docked by connector or locked by landing
        // gear, but a static grid (a base or station you are parked on) still blocks it.
        // With the size limit on, an attached grid larger than your vehicle (a carrier you are parked on) blocks it too.
        if (!(entity.GetTopMostParent() is MyCubeGrid hitGrid))
            return false;
        if (groupGrids.Contains(hitGrid))
            return true;
        if (hitGrid.IsStatic || !attachedGrids.Contains(hitGrid))
            return false;
        return !Config.AttachedSizeLimit || ConstructRadius(hitGrid) < ownRadius;
    }

    // The largest grid of the hit grid's rotor, hinge and piston group, so a large carrier's turrets
    // and doors block the camera as its hull does.
    private static float ConstructRadius(MyCubeGrid hitGrid)
    {
        var group = MyCubeGridGroups.Static.Mechanical.GetGroup(hitGrid);
        if (group == null)
            return hitGrid.PositionComp.LocalAABB.HalfExtents.Length();

        var radius = 0f;
        foreach (var node in group.Nodes)
            radius = Math.Max(radius, node.NodeData.PositionComp.LocalAABB.HalfExtents.Length());
        return radius;
    }

    // In a tunnel or bunker below the planet's generated surface, the terrain floor and the raise would
    // push the camera up into the ceiling, so only the downward ray and the collision cast apply there.
    private static bool IsUnderground(Vector3D pivot)
    {
        var planet = MyGamePruningStructure.GetClosestPlanet(pivot);
        if (planet == null)
            return false;

        var center = planet.PositionComp.GetPosition();
        var surface = planet.GetClosestSurfacePointGlobal(ref pivot);
        return Vector3D.DistanceSquared(pivot, center) < Vector3D.DistanceSquared(surface, center);
    }

    // Arm pitch at which the camera reaches the floor under it, at the current distance: the planet's
    // terrain, or whatever a ray straight down from the camera's spot finds first (a carrier deck,
    // rock, dug terrain; your own grids are skipped). The camera hinges there instead of sliding in
    // under your craft. In open air it is beyond the pitch limits.
    private static float FloorPitch(Vector3D pivot, double distance)
    {
        var below = pivot - heading * distance;
        var drop = distance + Config.GroundFloor;

        var planet = underground ? null : MyGamePruningStructure.GetClosestPlanet(below);
        if (planet != null)
        {
            var center = planet.PositionComp.GetPosition();
            var surface = planet.GetClosestSurfacePointGlobal(ref below);
            drop = Math.Min(drop, Vector3D.Distance(pivot, center) - Vector3D.Distance(surface, center));
        }

        // Owner, 2026-12-06: landed on a carrier and looking up, the deck pushed the camera under the craft.
        hits.Clear();
        MyPhysics.CastRay(below, below - up * drop, hits);
        foreach (var hit in hits)
        {
            if (!IsIgnored(hit.HkHitInfo.GetHitEntity() as MyEntity))
                drop = Math.Min(drop, Vector3D.Dot(below - hit.Position, up));
        }

        hits.Clear();
        return CameraMath.FloorPitch(drop - Config.GroundFloor, distance);
    }

    // Mouse steering for free look on Alt, turned into the cockpit's axes so the mouse turns the
    // ship as the camera sees it, even upside down. Pitch is about the hull's level right, not the
    // lagging camera's, so a pull-up in a hard turn doesn't roll the ship. It uses the camera's up,
    // so in a loop its axes turn to the cockpit's with the same ease as the view, and pulling back
    // keeps pulling the nose up over the top. In the plane camera the axes also turn with the
    // picture's roll (bank share, roll lag), so the mouse steers by the screen (CameraRig.SteeringAxes).
    public static void SteerFromCamera(Vector2 mouse, out Vector2 rotation, out float roll)
    {
        var hull = cockpit.WorldMatrix;
        rig.SteeringAxes(hull, out var right, out var steerUp);
        CameraMath.CameraRelativeSteer(mouse, right, steerUp, hull.Right, hull.Up, hull.Backward, out rotation, out roll);
    }

    // The world's top speed for the flying grid's size, as the game caps it (MyGridPhysics); 0 when
    // the environment isn't loaded, and PullBackTarget then uses its fallback.
    private static double TopSpeed() =>
        MySector.EnvironmentDefinition == null ? 0.0 : MyGridPhysics.GetShipMaxLinearVelocity(grid.GridSizeEnum);

    private static Vector3D AboveGround(Vector3D position)
    {
        var planet = underground ? null : MyGamePruningStructure.GetClosestPlanet(position);
        if (planet == null)
            return position;

        var center = planet.PositionComp.GetPosition();
        var surface = planet.GetClosestSurfacePointGlobal(ref position);
        return CameraMath.RaiseAboveGround(position, center, Vector3D.Distance(surface, center), Config.GroundFloor);
    }
}
