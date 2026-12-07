using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Elements;
using ClientPlugin.Settings.Tools;
using VRage.Input;

namespace ClientPlugin;

public enum MouseMode
{
    FreeLookOnAlt,
    MouseOnCamera,
}

public class Config : INotifyPropertyChanged
{
    #region Options

    // All tuning numbers live here. Defaults follow hub issue #791; tune them in game from the
    // Pulsar plugin config dialog.
    private bool enabled = true;
    private MouseMode mode = MouseMode.FreeLookOnAlt;

    // "/" is bound to nothing in vanilla Space Engineers or in WeaponCore.
    private Binding switchKey = new Binding(MyKeys.OemQuestion);
    private float pivotHeight = 1.5f;
    private float groundFloor = 2.5f;
    private float pitchMin = -60f;
    private float pitchMax = 85f;
    private float lookUpBlend = 12f;
    private float positionLag = 0.12f;
    private float zoomMin = 1.5f;
    private float zoomMax = 8f;
    private float chasePitch = -12f;

    #endregion

    #region User interface

    public readonly string Title = "GVK Ship Camera";

    [Separator("Camera")]
    [Checkbox(description: "Use this camera in third person while piloting in natural gravity")]
    public bool Enabled
    {
        get => enabled;
        set => SetField(ref enabled, value);
    }

    [Dropdown(description: "Free look on Alt: the mouse flies the ship and holding Alt aims the camera. Mouse on camera: the mouse only aims the camera and never reaches the gyros")]
    public MouseMode Mode
    {
        get => mode;
        set => SetField(ref mode, value);
    }

    [Keybind(description: "Switches between the two mouse modes while piloting")]
    public Binding SwitchKey
    {
        get => switchKey;
        set => SetField(ref switchKey, value);
    }

    [Separator("Tuning")]
    [Slider(0f, 5f, 0.1f, description: "Pivot height above the top of the grid (subgrids included)", unit: "m")]
    public float PivotHeight
    {
        get => pivotHeight;
        set => SetField(ref pivotHeight, value);
    }

    [Slider(0.5f, 6f, 0.1f, description: "The camera never goes lower than this above the ground", unit: "m")]
    public float GroundFloor
    {
        get => groundFloor;
        set => SetField(ref groundFloor, value);
    }

    [Slider(-89f, 0f, 1f, description: "Lowest view pitch (looking down)", unit: "°")]
    public float PitchMin
    {
        get => pitchMin;
        set => SetField(ref pitchMin, value);
    }

    [Slider(0f, 89f, 1f, description: "Highest view pitch (looking up)", unit: "°")]
    public float PitchMax
    {
        get => pitchMax;
        set => SetField(ref pitchMax, value);
    }

    [Slider(0f, 30f, 1f, description: "Looking up, the camera's drop slows to a stop over this angle, then only the view tilts; 0 holds it at pivot height", unit: "°")]
    public float LookUpBlend
    {
        get => lookUpBlend;
        set => SetField(ref lookUpBlend, value);
    }

    [Slider(0f, 1f, 0.01f, description: "How far the camera position lags behind (time constant); the view direction never lags", unit: "s")]
    public float PositionLag
    {
        get => positionLag;
        set => SetField(ref positionLag, value);
    }

    [Slider(0.5f, 5f, 0.1f, description: "Closest scroll zoom, in multiples of the grid size", unit: "x")]
    public float ZoomMin
    {
        get => zoomMin;
        set => SetField(ref zoomMin, value);
    }

    [Slider(2f, 20f, 0.5f, description: "Farthest scroll zoom, in multiples of the grid size", unit: "x")]
    public float ZoomMax
    {
        get => zoomMax;
        set => SetField(ref zoomMax, value);
    }

    [Slider(-45f, 15f, 1f, description: "Free look on Alt: view pitch relative to the hull while the camera follows it", unit: "°")]
    public float ChasePitch
    {
        get => chasePitch;
        set => SetField(ref chasePitch, value);
    }

    #endregion

    #region Property change notification boilerplate

    public static readonly Config Default = new Config();
    public static readonly Config Current = ConfigStorage.Load();

    public event PropertyChangedEventHandler PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    #endregion
}
