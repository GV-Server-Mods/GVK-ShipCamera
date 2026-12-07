using System.Reflection;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Layouts;
using HarmonyLib;
using Sandbox.Graphics.GUI;
using VRage.Plugins;

// Define assembly version when compiled by Pulsar
#if !LOCAL_BUILD
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

#endif
namespace ClientPlugin;

// ReSharper disable once UnusedType.Global
public class Plugin : IPlugin
{
    public const string Name = "GvkShipCamera";
    public static Plugin Instance { get; private set; }
    private SettingsGenerator settingsGenerator;
    private bool refreshSettings;

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    public void Init(object gameInstance)
    {
        Instance = this;
        Config.Current.ClampToSliders();
        Instance.settingsGenerator = new SettingsGenerator();

        var harmony = new Harmony(Name);
        harmony.PatchAll(Assembly.GetExecutingAssembly());
    }

    public void Dispose()
    {
        // IMPORTANT: Do NOT call harmony.UnpatchAll() here! It may break other plugins.
        Instance = null;
    }

    public void Update()
    {
        if (Sandbox.Game.World.MySession.Static == null)
            ShipCamera.Reset();

        if (!refreshSettings)
            return;

        // Rebuilt a frame after the click, so the dialog's controls aren't replaced mid-input.
        refreshSettings = false;
        if (settingsGenerator.Dialog.State == MyGuiScreenState.OPENED)
            settingsGenerator.Dialog.RecreateControls(false);
    }

    // Shows changed config values in an open settings dialog.
    public void RefreshSettingsDialog() => refreshSettings = true;

    // ReSharper disable once UnusedMember.Global
    public void OpenConfigDialog()
    {
        Instance.settingsGenerator.SetLayout<Simple>();
        MyGuiSandbox.AddScreen(Instance.settingsGenerator.Dialog);
    }
}
