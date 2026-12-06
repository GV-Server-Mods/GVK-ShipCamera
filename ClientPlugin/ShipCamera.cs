using System;
using System.Collections.Generic;
using ClientPlugin.Settings;
using HarmonyLib;
using Havok;
using Sandbox.Engine.Physics;
using Sandbox.Engine.Utils;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Debris;
using Sandbox.Game.GameSystems;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game.Entity;
using VRage.Input;
using VRageMath;

namespace ClientPlugin;

// Drives MyThirdPersonSpectator while piloting a cockpit in third person in natural gravity.
// The cockpit stays the camera controller, so WeaponCore keeps its reticle and aiming.
internal static class ShipCamera
{
    private const float Dt = 1f / 60f;

    // MyInputExtensions.GetRotation scales the mouse by 0.075 and then the whole vector by 9.
    public const float MouseToIndicator = 0.075f * 9f;

    // MyCockpit.Rotate: head angle degrees per rotation indicator unit, times mouse sensitivity.
    private const float IndicatorToDegrees = 0.13f;

    private const float StartZoom = 3f;
    private const float ChaseRate = 6f;
    private const float CameraRadius = 0.4f;
    private const float MinDistance = 4f;
    private const float MaxDistance = 200f;
    private const float MinGravity = 0.05f;
    private const int GroupRefreshTicks = 60;

    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> PositionSafe = Field<Vector3D>("m_positionSafe");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> Position = Field<Vector3D>("m_position");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> DesiredPosition = Field<Vector3D>("m_desiredPosition");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> Target = Field<Vector3D>("m_target");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, Vector3D> LastTarget = Field<Vector3D>("m_lastTarget");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, MatrixD> TargetOrientation = Field<MatrixD>("m_targetOrientation");
    private static readonly AccessTools.FieldRef<MyThirdPersonSpectator, bool> DisableSpring = Field<bool>("m_disableSpringThisFrame");

    private static readonly List<MyCubeGrid> groupGrids = new List<MyCubeGrid>();
    private static readonly List<MyPhysics.HitInfo> hits = new List<MyPhysics.HitInfo>(16);

    private static MyCockpit cockpit;
    private static MyCubeGrid grid;
    private static int lastFrame;
    private static int nextGroupRefresh;
    private static Vector3D heading;
    private static float pitch;
    private static float zoom = StartZoom;
    private static Vector3D lagged;
    private static Vector2 pendingLook;
    private static HkShape sphere;
    private static bool hasSphere;

    private static Config Config => Config.Current;

    private static AccessTools.FieldRef<MyThirdPersonSpectator, T> Field<T>(string name) =>
        AccessTools.FieldRefAccess<MyThirdPersonSpectator, T>(name);

    // True while this camera drives the view for the given controller.
    public static bool IsDriving(MyShipController controller) =>
        cockpit != null
        && controller == cockpit
        && MySession.Static?.CameraController == cockpit
        && !cockpit.IsInFirstPersonView;

    public static void AddLook(Vector2 rotationIndicator) => pendingLook += rotationIndicator;

    public static void AddZoom(int wheelDelta) => zoom = CameraMath.Zoom(zoom, wheelDelta, Config.ZoomMin, Config.ZoomMax);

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

        var up = -Vector3D.Normalize(gravity);
        var frame = MySession.Static.GameplayFrameCounter;
        var snap = controlled != cockpit || frame - lastFrame > 1;
        if (controlled != cockpit)
            Take(controlled, up);
        lastFrame = frame;

        // A split or merge moves the cockpit to another grid.
        if (grid != controlled.CubeGrid)
        {
            grid = controlled.CubeGrid;
            nextGroupRefresh = 0;
        }

        HandleSwitchKey();
        Aim(up);
        Place(spectator, up, snap);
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
        return gravity.Length() < MinGravity ? null : controlled;
    }

    private static void Take(MyCockpit controlled, Vector3D up)
    {
        cockpit = controlled;
        grid = controlled.CubeGrid;
        nextGroupRefresh = 0;
        var hull = controlled.WorldMatrix;
        heading = CameraMath.Flatten(hull.Forward, up, -hull.Up);
        pitch = CameraMath.ClampPitch(CameraMath.PitchOf(hull.Forward, up) + Config.ChasePitch, Config.PitchMin, Config.PitchMax);
        pendingLook = Vector2.Zero;
    }

    // Hands the camera back to vanilla without a jump of its target.
    private static void Release(MyThirdPersonSpectator spectator)
    {
        if (!cockpit.Closed)
        {
            var head = cockpit.GetHeadMatrix(true).Translation;
            Target(spectator) = head;
            LastTarget(spectator) = head;
        }

        DisableSpring(spectator) = true;
        cockpit = null;
        grid = null;
        groupGrids.Clear();
    }

    private static void HandleSwitchKey()
    {
        if (!Config.SwitchKey.HasPressed(MyInput.Static) || !(MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay))
            return;

        Config.Mode = Config.Mode == MouseMode.FreeLookOnAlt ? MouseMode.MouseOnCamera : MouseMode.FreeLookOnAlt;
        ConfigStorage.Save(Config);
        MyAPIGateway.Utilities.ShowNotification(Config.Mode == MouseMode.MouseOnCamera ? "Ship camera: mouse on camera" : "Ship camera: free look on Alt", 1500);
    }

    private static void Aim(Vector3D up)
    {
        heading = CameraMath.Flatten(heading, up, heading);
        var freeLook = Config.Mode == MouseMode.MouseOnCamera || MyInput.Static.IsLookAround();
        if (freeLook)
        {
            var degrees = MyInput.Static.GetMouseSensitivity() * IndicatorToDegrees;
            pitch -= pendingLook.X * degrees;
            heading = CameraMath.Yaw(heading, up, -pendingLook.Y * degrees);
        }
        else
        {
            var hull = cockpit.WorldMatrix;
            var follow = CameraMath.Follow(Dt, 1f / ChaseRate);
            heading = CameraMath.Flatten(Vector3D.Lerp(heading, CameraMath.Flatten(hull.Forward, up, heading), follow), up, heading);
            pitch += (CameraMath.PitchOf(hull.Forward, up) + Config.ChasePitch - pitch) * follow;
        }

        pitch = CameraMath.ClampPitch(pitch, Config.PitchMin, Config.PitchMax);
        pendingLook = Vector2.Zero;
    }

    private static void Place(MyThirdPersonSpectator spectator, Vector3D up, bool snap)
    {
        Measure(up, out var centerOfMass, out var top, out var size);
        var pivot = CameraMath.Pivot(centerOfMass, up, top, Config.PivotHeight);
        var distance = MathHelper.Clamp(size * zoom, MinDistance, MaxDistance);
        var look = CameraMath.Direction(heading, up, pitch);
        var orbit = CameraMath.Direction(heading, up, CameraMath.OrbitPitch(pitch, Config.LookUpBlend));
        var desired = pivot - orbit * distance;

        // The lag runs in the grid's moving frame, so the camera never trails a fast ship.
        if (snap)
            lagged = desired;
        else
            lagged = Vector3D.Lerp(lagged + grid.Physics.LinearVelocity * Dt, desired, CameraMath.Follow(Dt, Config.PositionLag));

        var position = AboveGround(Collide(pivot, lagged));

        var viewUp = Vector3D.Normalize(up - look * Vector3D.Dot(up, look));
        TargetOrientation(spectator) = MatrixD.CreateWorld(Vector3D.Zero, look, viewUp);
        Target(spectator) = position + look * distance;
        LastTarget(spectator) = Target(spectator);
        PositionSafe(spectator) = position;
        Position(spectator) = position;
        DesiredPosition(spectator) = position;

        // Vanilla's "no room" timer would force the cockpit to first person.
        spectator.ResetInternalTimers();
    }

    private static void Measure(Vector3D up, out Vector3D centerOfMass, out double top, out double size)
    {
        if (MySession.Static.GameplayFrameCounter >= nextGroupRefresh || groupGrids.Count == 0)
        {
            nextGroupRefresh = MySession.Static.GameplayFrameCounter + GroupRefreshTicks;
            groupGrids.Clear();
            MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid, groupGrids);
        }

        var reference = grid.PositionComp.WorldAABB.Center;
        var weighted = Vector3D.Zero;
        var mass = 0.0;
        top = double.MinValue;
        size = 0.0;
        foreach (var member in groupGrids)
        {
            if (member.Closed)
                continue;

            var world = member.WorldMatrix;
            var box = member.PositionComp.LocalAABB;
            var center = Vector3D.Transform((Vector3D)box.Center, ref world);
            top = Math.Max(top, CameraMath.TopAlong(up, center, world.Right, world.Up, world.Backward, box.HalfExtents));
            size = Math.Max(size, Vector3D.Distance(center, reference) + box.HalfExtents.Length());

            var physics = member.Physics;
            if (physics != null && physics.Mass > 0f)
            {
                weighted += physics.CenterOfMassWorld * physics.Mass;
                mass += physics.Mass;
            }
        }

        centerOfMass = mass > 0.0 ? weighted / mass : reference;
        if (top == double.MinValue)
            top = Vector3D.Dot(centerOfMass, up);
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
        return entity.GetTopMostParent() is MyCubeGrid hitGrid && groupGrids.Contains(hitGrid);
    }

    private static Vector3D AboveGround(Vector3D position)
    {
        var planet = MyGamePruningStructure.GetClosestPlanet(position);
        if (planet == null)
            return position;

        var center = planet.PositionComp.GetPosition();
        var surface = planet.GetClosestSurfacePointGlobal(ref position);
        return CameraMath.RaiseAboveGround(position, center, Vector3D.Distance(surface, center), Config.GroundFloor);
    }
}
