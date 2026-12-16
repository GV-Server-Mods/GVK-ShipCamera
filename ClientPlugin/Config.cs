using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Elements;
using ClientPlugin.Settings.Tools;
using VRage.Input;
using VRageMath;

namespace ClientPlugin;

public class Config : INotifyPropertyChanged
{
    #region Options

    // All tuning numbers live here. Defaults follow hub issue #791; tune them in game from the
    // Pulsar plugin config dialog.
    private bool enabled = true;
    private MouseMode mode = MouseMode.FreeLookOnAlt;
    // Owner, 2026-12-13: plane chase, phase 1 of plane mode.
    private CameraType cameraType = CameraType.Rover;
    // Owner, 2026-12-13: cockpit profiles (CockpitTags). A config saved before this value existed has
    // none, and XmlSerializer keeps this default: on.
    private bool useCockpitTags = true;
    private bool cameraRelativeSteering = MouseModes.DefaultCameraRelative;
    // Owner, 2026-12-13: flight-assist compatibility (Steering). A config saved before this value
    // existed has none, and XmlSerializer keeps this default: off since 2026-12-15, so it loads as
    // "always on" (MouseModes.SteeringDefault). A config that saved it keeps what it saved.
    private bool stepAsideForGyroOverride = MouseModes.DefaultStepAside;
    private bool returnToCenter = true;
    private bool attachedSizeLimit = true;

    // "/" is bound to nothing in vanilla Space Engineers or in WeaponCore.
    private Binding switchKey = new Binding(MyKeys.OemQuestion);
    private float pivotLevel = 100f;
    private float groundFloor = 2.5f;
    private float pitchMin = -60f;
    private float pitchMax = 85f;
    // Owner, 2026-12-06: the gentlest blend, the slider's maximum.
    private float lookUpBlend = 30f;
    private float lookUpFraming = 20f;
    // Owner, 2026-12-06: any lag caused motion sickness, so it starts off.
    private float positionLag = 0f;
    // Owner, 2026-12-06: 50% felt best; 0% is the old circle, so it needs no on/off toggle.
    private float ellipseShape = 50f;
    private float zoomMin = 1.5f;
    private float zoomMax = 8f;
    private float chasePitch = -15f;
    // Owner, 2026-12-13: the loop view can be turned off, and its nose angles set per side.
    private bool invertedView = true;
    private float invertedNoseUp = (float)CameraMath.ManeuverNoseUpDeg;
    private float invertedNoseDown = (float)CameraMath.ManeuverNoseDownDeg;
    private float planePivotLevel = CameraTypes.PlanePivotDefault;
    private float planeChasePitch = CameraTypes.PlaneChaseDefault;
    // Owner, 2026-12-14: roll lag and bank share (CameraTypes.RollLagDefault, BankShareDefault).
    private float planeRollLag = CameraTypes.RollLagDefault;
    private float planeBankShare = CameraTypes.BankShareDefault;
    // Owner, 2026-12-14: speed pull-back, off by default (CameraMath.PullBackTarget).
    private float planePullBack = CameraTypes.PullBackDefault;

    #endregion

    #region User interface

    public readonly string Title = "Rover Camera";

    [Separator("Camera")]
    [Checkbox(description: "On: this camera replaces the vanilla third-person camera\nin any cockpit, on planets and in space.\nOff: the vanilla camera")]
    public bool Enabled
    {
        get => enabled;
        set => SetField(ref enabled, value);
    }

    [Dropdown(label: "Mouse mode", description: "Free look on Alt: the mouse flies the ship;\nhold Alt to look around.\nMouse on camera: the mouse only moves the camera,\nand keys or a gamepad fly the ship.\nVanilla: the game's own camera and controls;\nthe plugin changes nothing.\nPassenger seats use mouse on camera, or vanilla")]
    public MouseMode Mode
    {
        get => mode;
        set => SetField(ref mode, value);
    }

    [Dropdown(label: "Camera type", description: "Rover: on planets the camera keeps gravity's up, so the\nhorizon stays level; in a loop it can turn to your vehicle's up\n(Inverted view).\nPlane: the camera keeps your vehicle's up everywhere,\nas in space: it rolls with the plane and follows it\nthrough loops and rolls. It circles a lower point\nand sits just above the flight line (the Plane settings).\nSwitching while seated eases over one second")]
    public CameraType CameraType
    {
        get => cameraType;
        set => SetField(ref cameraType, value);
    }

    [Checkbox(label: "Use cockpit tags", description: "On: a cockpit whose Custom Data has a\n[Rover/Plane Camera] section sets the camera for it:\nthe camera type, inverted view, nose angles, zoom range,\nlook limits, position lag, and the plane camera's roll\nlag, bank share and speed pull-back. Position lag, roll\nlag, bank share and speed pull-back can only be\nlowered, never raised past your own.\nA seat without one uses the main cockpit's.\nYour mouse mode, keys and steering never change.\nOff: your own settings everywhere")]
    public bool UseCockpitTags
    {
        get => useCockpitTags;
        set => SetField(ref useCockpitTags, value);
    }

    // One dropdown over the two saved values below (MouseModes.SteeringFrom); not saved itself.
    [XmlIgnore]
    [Dropdown(label: "Camera-relative steering", description: "Free look on Alt.\nCamera-relative: the mouse turns the ship the way the camera\nsees it, so mouse up still raises the nose on screen\nwhen you fly upside down.\nOff: the mouse turns the ship in its own axes, as in vanilla.\nAlways on (default): camera-relative all the time,\nflight assist mouse aim included.\nOn unless gyro override: camera-relative, but while\nany gyro on the ship has Override on, the mouse works\nas in vanilla, for scripts or mods that fly the ship\nthrough Override and read the mouse in its own axes.\nCamera-relative returns when Override is off.\nA cockpit with a [Flight Assist] section is always\ncamera-relative, unless the section turns mouse aim off.\nIn the plane camera, camera-relative steers by the picture:\nmouse up moves the nose up the screen at any bank share\nor roll lag. Off steers the plane's own axes")]
    public CameraSteering Steering
    {
        get => MouseModes.SteeringFrom(cameraRelativeSteering, stepAsideForGyroOverride);
        set
        {
            bool cameraRelative = cameraRelativeSteering, stepAside = stepAsideForGyroOverride;
            MouseModes.SavedValues(value, ref cameraRelative, ref stepAside);
            CameraRelativeSteering = cameraRelative;
            StepAsideForGyroOverride = stepAside;
            OnPropertyChanged(nameof(Steering));
        }
    }

    // Saved values behind Steering, kept under their old names: older configs load unchanged, and
    // the PluginHub build (which reads only this one) still reads a config this build saved.
    public bool CameraRelativeSteering
    {
        get => cameraRelativeSteering;
        set => SetField(ref cameraRelativeSteering, value);
    }

    public bool StepAsideForGyroOverride
    {
        get => stepAsideForGyroOverride;
        set => SetField(ref stepAsideForGyroOverride, value);
    }

    [Checkbox(description: "Free look on Alt.\nOn: releasing Alt swings the camera back behind the ship.\nOff: the camera keeps the angle you left it at\nand turns with the ship")]
    public bool ReturnToCenter
    {
        get => returnToCenter;
        set => SetField(ref returnToCenter, value);
    }

    [Checkbox(label: "Only pass through smaller attached grids", description: "The camera passes through grids docked to your vehicle\nby connector or landing gear.\nOn: only grids smaller than your vehicle,\nso a carrier you're parked on still blocks it.\nOff: all of them.\nStations and other static grids always block it")]
    public bool AttachedSizeLimit
    {
        get => attachedSizeLimit;
        set => SetField(ref attachedSizeLimit, value);
    }

    [Keybind(label: "Mouse mode key", description: "Cycles the mouse mode while you sit in a cockpit in third person:\nfree look on Alt, mouse on camera, vanilla")]
    public Binding SwitchKey
    {
        get => switchKey;
        set => SetField(ref switchKey, value);
    }

    [Separator("Tuning")]
    [Slider(0f, 150f, 5f, description: "Rover camera. Height of the point the camera circles:\n0% is the centre of mass, 100% the roof,\n150% half your vehicle's height above the roof.\nHigher lifts the camera to look down on your vehicle;\nlower brings it level with it", unit: "%")]
    public float PivotLevel
    {
        get => pivotLevel;
        set => SetField(ref pivotLevel, value);
    }

    [Slider(0.5f, 6f, 0.1f, description: "The lowest the camera goes above the ground or a deck;\nwhen you look up, it stops here and only the view tilts.\nRaise it if the camera scrapes rocks and bumps;\nlower it to look up from closer to the ground", unit: "m")]
    public float GroundFloor
    {
        get => groundFloor;
        set => SetField(ref groundFloor, value);
    }

    [Slider(CockpitTags.LookDownLow, 0f, 1f, label: "Look down limit", description: "How far down you can look.\nLower lets you look further down,\nto nearly straight down at -89°.\n0° stops at level", unit: "°")]
    public float PitchMin
    {
        get => pitchMin;
        set => SetField(ref pitchMin, value);
    }

    [Slider(0f, CockpitTags.LookUpHigh, 1f, label: "Look up limit", description: "How far up you can look.\nHigher lets you look further up,\nto nearly straight up at 89°.\n0° stops at level", unit: "°")]
    public float PitchMax
    {
        get => pitchMax;
        set => SetField(ref pitchMax, value);
    }

    [Slider(0f, 30f, 1f, label: "Look-up blend", description: "How gradually the camera's motion changes\nas you tilt the view up past level\nand as it settles onto the ground floor.\nHigher is smoother; lower is sharper,\nand 0° turns a sudden corner", unit: "°")]
    public float LookUpBlend
    {
        get => lookUpBlend;
        set => SetField(ref lookUpBlend, value);
    }

    [Slider(0f, 35f, 1f, label: "Look-up framing", description: "Rover camera. When you look up, the view tilts up\nto this much more than the camera swings,\nso you see past your vehicle instead of at its belly.\nHigher drops your vehicle further down the screen;\n0° keeps it in the middle", unit: "°")]
    public float LookUpFraming
    {
        get => lookUpFraming;
        set => SetField(ref lookUpFraming, value);
    }

    [Slider(0f, CockpitTags.LagMax, 0.01f, description: "How long the camera takes to catch up\nwhen your vehicle speeds up, slows or turns.\nHigher gives a looser, floatier follow;\n0 keeps the camera locked to your vehicle.\nWhere the camera looks never lags", unit: "s")]
    public float PositionLag
    {
        get => positionLag;
        set => SetField(ref positionLag, value);
    }

    [Slider(0f, 100f, 5f, description: "Stretches the camera's circle around a long vehicle\ninto an oval; the distance behind and ahead stays the same.\nHigher brings the camera closer at the sides,\nup to your vehicle's own proportions at 100%.\n0% is a plain circle", unit: "%")]
    public float EllipseShape
    {
        get => ellipseShape;
        set => SetField(ref ellipseShape, value);
    }

    [Slider(CockpitTags.ZoomMinLow, CockpitTags.ZoomMinHigh, 0.1f, label: "Closest zoom", description: "How close Alt+scroll can zoom in,\nin multiples of your vehicle's size.\nLower lets you zoom in closer", unit: "x")]
    public float ZoomMin
    {
        get => zoomMin;
        set => SetField(ref zoomMin, value);
    }

    [Slider(CockpitTags.ZoomMaxLow, CockpitTags.ZoomMaxHigh, 0.5f, label: "Farthest zoom", description: "How far Alt+scroll can zoom out,\nin multiples of your vehicle's size.\nHigher lets you zoom out farther", unit: "x")]
    public float ZoomMax
    {
        get => zoomMax;
        set => SetField(ref zoomMax, value);
    }

    [Slider(-45f, 15f, 1f, label: "Chase angle", description: "Rover camera, free look on Alt: the view's angle\nto your vehicle's nose while the camera follows behind.\nLower lifts the camera to look down on your vehicle;\nhigher brings it level, and above 0° it looks up", unit: "°")]
    public float ChasePitch
    {
        get => chasePitch;
        set => SetField(ref chasePitch, value);
    }

    [Separator("Inverted view")]
    [Checkbox(label: "Inverted view", description: "Rover camera, free look on Alt, on planets.\nOn: in a loop or a split-S the camera turns to your vehicle's up\nand follows it over the top; INVERTED VIEW shows meanwhile.\nOff: the camera always keeps gravity's up,\nso it swings round at the top of a loop\nand at the bottom of a split-S.\nTurned off during a loop, it takes effect once the loop ends")]
    public bool InvertedView
    {
        get => invertedView;
        set => SetField(ref invertedView, value);
    }

    [Slider(InvertedAngleMin, InvertedNoseUpMax, 1f, label: "Inverted view: nose-up angle", description: "How steeply the nose must climb before the camera\nturns to your vehicle's up: 15° less (but at least 57°)\nonce the plane is past upside down, and back 10° below.\nLower switches earlier in a climb;\nhigher keeps the level camera longer.\nIt stops at 57°: a wide barrel roll lifts the nose to 54°", unit: "°")]
    public float InvertedNoseUp
    {
        get => invertedNoseUp;
        set => SetField(ref invertedNoseUp, value);
    }

    [Slider(InvertedAngleMin, InvertedNoseDownMax, 1f, label: "Inverted view: nose-down angle", description: "How steeply the nose must dive before the camera\nturns to your vehicle's up: 15° less (but at least 57°)\nonce the plane is past upside down, and back 10° above.\nLower switches earlier in a dive or a split-S;\nhigher keeps the level camera longer.\nIt stops at 57°: a wide barrel roll drops the nose to 54°.\nIt stops at 82°: a dive that never reaches the angle\nflips the level camera at the bottom", unit: "°")]
    public float InvertedNoseDown
    {
        get => invertedNoseDown;
        set => SetField(ref invertedNoseDown, value);
    }

    [Separator("Plane")]
    [Slider(CameraTypes.PivotMin, CameraTypes.PivotMax, 5f, label: "Plane: pivot level", description: "Plane camera. Height of the point the camera circles:\n0% is the centre of mass, 100% the roof.\nHigher puts the plane lower on screen;\nlower centres it", unit: "%")]
    public float PlanePivotLevel
    {
        get => planePivotLevel;
        set => SetField(ref planePivotLevel, value);
    }

    [Slider(CameraTypes.ChaseMin, CameraTypes.ChaseMax, 1f, label: "Plane: chase angle", description: "Plane camera, free look on Alt: the view's angle\nto the plane's nose while the camera follows behind.\nLower lifts the camera to look down on the plane;\nhigher brings it level with the flight line,\nwhere the plane hides what lies ahead", unit: "°")]
    public float PlaneChasePitch
    {
        get => planeChasePitch;
        set => SetField(ref planeChasePitch, value);
    }

    [Slider(0f, CameraTypes.RollLagMax, 0.05f, label: "Plane: roll lag", description: "Plane camera. How late the camera banks after your plane.\nHigher lets the picture roll in softly behind a snap roll;\n0 banks with the plane at once.\nThe camera never falls more than about 45° behind.\nWith camera-relative steering the mouse follows the picture,\nflight assist mouse aim included.\nWith steering in the plane's own axes (Off, or on unless\ngyro override while a flight assist flies), keep it low:\nthe lag tilts the mouse's axes while the plane rolls", unit: "s")]
    public float PlaneRollLag
    {
        get => planeRollLag;
        set => SetField(ref planeRollLag, value);
    }

    [Slider(0f, CameraTypes.BankShareMax, 5f, label: "Plane: bank share", description: "Plane camera, on planets. How much of your plane's bank\nthe camera copies; lower is calmer.\n100% banks fully with the plane; 0% keeps the horizon level;\n50% is the default.\nWith camera-relative steering the mouse follows the picture:\nbelow 100% a pull-up in a bank climbs more than it turns.\nFlight assist mouse aim then works at any bank share.\nWith steering in the plane's own axes (Off, or on unless\ngyro override while a flight assist flies), keep it at 100%:\nthose axes match the picture only at 100%.\nIt banks fully when you fly near straight up or down\nor upside down, so loops never flip", unit: "%")]
    public float PlaneBankShare
    {
        get => planeBankShare;
        set => SetField(ref planeBankShare, value);
    }

    [Slider(0f, CameraMath.PullBackMax, 5f, label: "Plane: speed pull-back", description: "Plane camera. How much farther back the camera sits at\nthe world's top speed, as a share of its distance:\n25% sits a quarter as far again, 50% half as far again.\nIt starts at a quarter of the top speed and eases in\nand out over a second or two, so a boost or a stall\nnever jerks the camera. It can go past Farthest zoom,\nbut never past 120 m.\nOnly the distance changes, never where you aim.\n0% (default) is off", unit: "%")]
    public float PlanePullBack
    {
        get => planePullBack;
        set => SetField(ref planePullBack, value);
    }

    // The nose angles' slider range, CameraRig keeps them in it too (CameraMath.NoseAngle). Below
    // InvertedAngleMin a wide barrel roll would switch views (its nose reaches 53.5 degrees); above
    // InvertedNoseDownMax an 85 degree dive never switches, and the level camera flips through its
    // bottom (one-frame change 28.6, over the limit of 25).
    public const float InvertedAngleMin = (float)CameraMath.ManeuverOverTopMinDeg;
    public const float InvertedNoseUpMax = (float)CameraMath.ManeuverNoseUpMaxDeg;
    public const float InvertedNoseDownMax = (float)CameraMath.ManeuverNoseDownMaxDeg;

    // Keeps every slider value inside its slider's range, so a hand-edited config file can't push the
    // camera beyond what the dialog allows (for example the pivot far above the grid).
    public void ClampToSliders()
    {
        var defaults = new Config();
        foreach (var property in typeof(Config).GetProperties())
        {
            if (property.PropertyType != typeof(float) || !(property.GetCustomAttributes(typeof(SliderAttribute), false) is SliderAttribute[] { Length: 1 } sliders))
                continue;

            // Clamp passes NaN through (a hand-edited file), and NaN would break every camera matrix.
            var value = (float)property.GetValue(this);
            property.SetValue(this, float.IsNaN(value) ? property.GetValue(defaults) : MathHelper.Clamp(value, sliders[0].Min, sliders[0].Max));
        }
    }

    // The settings generator binds buttons to static methods, in this order after every setting.
    // A default button is a fixed width and doesn't shrink its text (SettingsTextFitTests). Owner,
    // 2026-12-15: "Save my settings to this cockpit" ran past both ends of it.
    [Button("Save to this cockpit", "Writes your camera settings (camera type, inverted view,\nnose angles, zoom range, position lag, look limits,\nplane roll lag, bank share and speed pull-back) into the Custom Data of the seat you sit in, as a\n[Rover/Plane Camera] section, so the cockpit sets them for everyone who flies it.\nOnly that section is replaced; anything else in the\nCustom Data stays as it is.\nNot seated, or the cockpit can't take it: the section\nis copied to the clipboard, to paste into a cockpit's Custom Data")]
    public static void SaveToCockpit() => ShipCamera.SaveSettingsToCockpit();

    [Button("Reset to defaults", "Puts every setting back to its default, the mouse mode and key included")]
    public static void ResetToDefaults()
    {
        var defaults = new Config();
        foreach (var property in typeof(Config).GetProperties())
        {
            if (property.CanRead && property.CanWrite)
                property.SetValue(Current, property.GetValue(defaults));
        }

        ShipCamera.SaveConfig();
        Plugin.Instance?.RefreshSettingsDialog();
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
