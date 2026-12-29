using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Sandbox.Engine.Utils;
using Sandbox.Game.Entities;
using Sandbox.Game.Gui;
using VRage.Game.Entity;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace ClientPlugin.Patches;

// The HUD's artificial horizon takes the cockpit's orientation from its WorldMatrix; while this camera
// drives, ShipCamera.HorizonMatrix hands it a replacement. The postfix only notes that the horizon ran;
// the ship-up marker draws later, from HudDrawPatch. If a game update renames the method, the patch
// is skipped and the plugin still loads.
[HarmonyPatch]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class HorizonPatch
{
    private static readonly MethodBase Target = AccessTools.Method(typeof(MyGuiScreenHudSpace), "DrawArtificialHorizonAndAltitude");
    private static readonly MethodInfo WorldMatrix = AccessTools.PropertyGetter(typeof(MyEntity), nameof(MyEntity.WorldMatrix));

    [HarmonyPrepare]
    public static bool Prepare() => Target != null && WorldMatrix != null;

    [HarmonyTargetMethod]
    public static MethodBase TargetMethod() => Target;

    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var horizonMatrix = AccessTools.Method(typeof(ShipCamera), nameof(ShipCamera.HorizonMatrix));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(WorldMatrix))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = horizonMatrix;
            }

            yield return instruction;
        }
    }

    // Draws nothing: other plugins that smooth the horizon (SmoothFrames) take the first text drawn
    // inside this method for the altitude readout, so the ship-up marker must not draw here.
    [HarmonyPostfix]
    public static void Postfix() => ShipCamera.MarkHorizonDrawn();
}

// The ship-up marker draws here, after the HUD screen's Draw has run the horizon, so it shows and
// hides with the HUD exactly as when it drew inside the horizon method, and no plugin that watches
// that method sees its text. Draw is a public override; if a game update changes it, the patch is
// skipped and the marker stays off.
[HarmonyPatch]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class HudDrawPatch
{
    private static readonly MethodBase Target = AccessTools.DeclaredMethod(typeof(MyGuiScreenHudSpace), "Draw", Type.EmptyTypes);

    [HarmonyPrepare]
    public static bool Prepare() => Target != null;

    [HarmonyTargetMethod]
    public static MethodBase TargetMethod() => Target;

    private static bool failed;

    // An error turns the marker off and logs once, so it can never break the game's HUD draw.
    [HarmonyPostfix]
    public static void Postfix()
    {
        if (failed)
            return;

        try
        {
            ShipCamera.DrawShipUpIndicator();
        }
        catch (Exception e)
        {
            failed = true;
            MyLog.Default.Error($"{Plugin.Name}: ship-up marker turned off after an error: {e}");
        }
    }
}

[HarmonyPatch(typeof(MyThirdPersonSpectator))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyThirdPersonSpectatorPatch
{
    private static bool failed;

    // The first error (for example a game update renamed a field the camera writes) turns the camera
    // off until the game restarts and logs once, instead of throwing every frame.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyThirdPersonSpectator.Update))]
    public static bool UpdatePrefix(MyThirdPersonSpectator __instance)
    {
        if (failed)
            return true;

        try
        {
            return !ShipCamera.Tick(__instance);
        }
        catch (Exception e)
        {
            failed = true;
            ShipCamera.Reset();
            MyLog.Default.Error($"{Plugin.Name}: camera turned off after an error: {e}");
            return true;
        }
    }

    // Alt + scroll wheel zooms by grid size instead of the vanilla distance. Without Alt the wheel is
    // left to WeaponCore, which cycles targets with it unless Alt, Ctrl or Shift is held.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyThirdPersonSpectator.UpdateZoom))]
    public static bool UpdateZoomPrefix()
    {
        if (!(Sandbox.Game.World.MySession.Static?.ControlledEntity is MyShipController controller) || !ShipCamera.IsDriving(controller))
            return true;

        if (MyInput.Static.IsAnyAltKeyPressed())
            ShipCamera.AddZoom(MyInput.Static.DeltaMouseScrollWheelValue());
        return false;
    }
}

[HarmonyPatch(typeof(MyCockpit))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyCockpitPatch
{
    // Look-around (Alt), or a mod's view turn (ModViewTurn), turns this camera instead of the
    // cockpit's head angles.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyCockpit.Rotate))]
    public static bool RotatePrefix(MyCockpit __instance, Vector2 rotationIndicator)
    {
        if (!ShipCamera.IsDriving(__instance))
            return true;

        ShipCamera.TurnView(__instance, rotationIndicator);
        return false;
    }
}

[HarmonyPatch(typeof(MyShipController))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyShipControllerPatch
{
    // Mouse on camera: the mouse part of the rotation goes to the camera, never to the gyros.
    // Free look on Alt: the mouse part steers relative to the camera, not the hull, as the
    // Camera-relative steering setting says (MouseModes.SteersRelativeToCamera; the gyro scan runs
    // only for "on unless gyro override").
    // Keys and gamepad still rotate the ship in its own axes.
    // A cockpit that is not flying the grid (passenger seat, non-main cockpit) stores the input in a
    // sync value whose change event calls MoveAndRotate again (MyShipController.ClientStateOnValueChanged).
    // Changing the input again on that nested call never settles and overflows the stack, so the
    // input is changed only on the outer call.
    // Runs after other plugins' prefixes. When the game (cutscenes, the black-screen fade) or another
    // plugin (TargetView's painter key) has already taken the mouse out, the input is left alone.
    private static bool inMoveAndRotate;

    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    [HarmonyPatch(nameof(MyShipController.MoveAndRotate), typeof(Vector3), typeof(Vector2), typeof(float))]
    public static void MoveAndRotatePrefix(MyShipController __instance, ref Vector2 rotationIndicator, ref float rollIndicator, out bool __state)
    {
        __state = false;
        if (inMoveAndRotate || MyGuiScreenGamePlay.DisableInput || !ShipCamera.IsDriving(__instance) || MyInput.Static.IsLookAround())
            return;

        var mouse = new Vector2(MyInput.Static.GetMouseYForGamePlayF(), MyInput.Static.GetMouseXForGamePlayF()) * ShipCamera.MouseToIndicator;
        if (rotationIndicator == Vector2.Zero && mouse != Vector2.Zero)
            return;

        __state = inMoveAndRotate = true;
        ShipCamera.Steered(Vector2.Zero, Vector2.Zero);
        if (ShipCamera.Mode == MouseMode.MouseOnCamera)
        {
            rotationIndicator -= mouse;
            ShipCamera.AddLook(mouse);
        }
        else if ((mouse != Vector2.Zero || ShipCamera.BankHoldPending) && Config.Current.Steering is var steering && steering != CameraSteering.Off
                 && MouseModes.SteersRelativeToCamera(ShipCamera.IsFlying(__instance), steering,
                     steering == CameraSteering.OnUnlessGyroOverride && ShipCamera.GyrosOverridden(__instance), ShipCamera.ModTurnsView))
        {
            // The bank hold keeps running a moment after the mouse stops, while the ship settles.
            var keysUsed = rollIndicator != 0f || rotationIndicator != mouse;
            var rotation = Vector2.Zero;
            var roll = 0f;
            if (mouse != Vector2.Zero)
                ShipCamera.SteerFromCamera(mouse, out rotation, out roll);
            ShipCamera.HoldBank(mouse != Vector2.Zero, keysUsed, ref rotation, ref roll);
            var unsteered = rotationIndicator;
            rotationIndicator += rotation - mouse;
            rollIndicator += roll;
            ShipCamera.Steered(unsteered, rotationIndicator);
        }
        else
            ShipCamera.ForgetBank();
    }

    [HarmonyFinalizer]
    [HarmonyPatch(nameof(MyShipController.MoveAndRotate), typeof(Vector3), typeof(Vector2), typeof(float))]
    public static void MoveAndRotateFinalizer(bool __state)
    {
        if (__state)
            inMoveAndRotate = false;
    }
}
