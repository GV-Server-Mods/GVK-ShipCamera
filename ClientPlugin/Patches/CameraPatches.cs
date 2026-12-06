using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using Sandbox.Engine.Utils;
using Sandbox.Game.Entities;
using VRage.Input;
using VRageMath;

namespace ClientPlugin.Patches;

[HarmonyPatch(typeof(MyThirdPersonSpectator))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyThirdPersonSpectatorPatch
{
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyThirdPersonSpectator.Update))]
    public static bool UpdatePrefix(MyThirdPersonSpectator __instance) => !ShipCamera.Tick(__instance);

    // The scroll wheel zooms by grid size instead of the vanilla distance.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyThirdPersonSpectator.UpdateZoom))]
    public static bool UpdateZoomPrefix()
    {
        if (!(Sandbox.Game.World.MySession.Static?.ControlledEntity is MyShipController controller) || !ShipCamera.IsDriving(controller))
            return true;

        ShipCamera.AddZoom(MyInput.Static.DeltaMouseScrollWheelValue());
        return false;
    }
}

[HarmonyPatch(typeof(MyCockpit))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyCockpitPatch
{
    // Look-around (Alt) turns this camera instead of the cockpit's head angles.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyCockpit.Rotate))]
    public static bool RotatePrefix(MyCockpit __instance, Vector2 rotationIndicator)
    {
        if (!ShipCamera.IsDriving(__instance))
            return true;

        ShipCamera.AddLook(rotationIndicator);
        return false;
    }
}

[HarmonyPatch(typeof(MyShipController))]
[SuppressMessage("ReSharper", "UnusedType.Global")]
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public static class MyShipControllerPatch
{
    // Mouse on camera: the mouse part of the rotation goes to the camera, never to the gyros.
    // Keys and gamepad still rotate the ship.
    [HarmonyPrefix]
    [HarmonyPatch(nameof(MyShipController.MoveAndRotate), typeof(Vector3), typeof(Vector2), typeof(float))]
    public static void MoveAndRotatePrefix(MyShipController __instance, ref Vector2 rotationIndicator)
    {
        if (Config.Current.Mode != MouseMode.MouseOnCamera || !ShipCamera.IsDriving(__instance) || MyInput.Static.IsLookAround())
            return;

        var mouse = new Vector2(MyInput.Static.GetMouseYForGamePlayF(), MyInput.Static.GetMouseXForGamePlayF()) * ShipCamera.MouseToIndicator;
        rotationIndicator -= mouse;
        ShipCamera.AddLook(mouse);
    }
}
