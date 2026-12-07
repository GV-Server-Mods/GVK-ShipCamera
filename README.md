# GVK-ShipCamera
Pulsar client plugin: ship camera that can look up at aircraft without jamming under the hull (GVK hub #791)

A prototype for the GV: Deserts of Kharak server. The vanilla third-person camera orbits the cockpit, and when the ground blocks that orbit it pulls in under the hull. This plugin replaces that camera while you pilot a cockpit in third person in natural gravity.

## What it does

- **Up is opposite gravity.** The camera orbits a pivot above your grid: the centre of mass, raised to the top of the grid (subgrids included) plus a margin. It stays level when the hull pitches or rolls.
- **Looking up**, the camera stops dropping and stays there; only the view tilts, so you see the sky, not your hull. The look-up blend angle sets how gently the drop slows to a stop: at 0 the camera holds at pivot height, and a larger blend lets it settle a little lower. It never climbs back up.
- **The ground is a floor.** The camera never goes below the ground plus a margin; it rises instead. Other grids and rock walls pull the camera in, as in vanilla.
- **Position lags slightly; the view never does.** The lag runs with the ship, so a fast ship isn't trailed.
- **Scroll zoom** is a multiple of the grid's size, so a rover and a carrier both frame well.
- **Vanilla elsewhere:** in space, in first person, at turret controls and in camera blocks.

The cockpit stays the game's camera controller, so WeaponCore's reticle, click-to-target and manual turret aim keep working and aim where the camera looks.

## Mouse modes

Press **`/`** while piloting to switch modes. A note on screen shows the new mode.

| Mode | Mouse | Camera |
|---|---|---|
| Free look on Alt (default) | Flies the ship, as in vanilla. Hold Alt to aim the camera instead. | Follows the hull's heading; while Alt is held its heading is fixed in the world. |
| Mouse on camera | Only aims the camera. The plugin keeps it from the gyros, so this works with gyros on. Keys and gamepad still rotate the ship. | Heading fixed in the world: turning the hull doesn't swing it. |

Free look on Alt follows the hull because the mouse steers the hull there; mouse on camera stays world-fixed (owner, 2026-12-06).

`/` is unbound in vanilla and in WeaponCore, which uses Alt, Ctrl, Shift, R, Middle mouse, NumPad0, Decimal and Page Up/Down. Rebind it in the config dialog.

## Tuning

Open Pulsar's plugin list, select **GVK Ship Camera** and click **Settings**. Every number lives in `ClientPlugin/Config.cs`:

| Setting | Default | |
|---|---|---|
| Pivot height | 1.5 m | above the top of the grid |
| Ground floor | 2.5 m | lowest camera height above ground |
| Pitch min / max | -60° / 85° | view pitch limits |
| Look-up blend | 12° | how gently the camera's drop slows to a stop when looking up |
| Position lag | 0.12 s | time constant; 0 = none |
| Zoom min / max | 1.5x / 8x | scroll range, in multiples of grid size |
| Chase pitch | -12° | free look on Alt: view pitch relative to the hull |

## Build

Needs Space Engineers, the .NET 10 SDK and the .NET Framework 4.8.1 Developer Pack ([client plugin template](https://github.com/CometWorks/client-plugin-template) prerequisites).

```
dotnet build ClientPlugin/ClientPlugin.csproj -c Release
dotnet test Tests/GvkShipCamera.Tests.csproj
```

With only the .NET 9 SDK, build the Legacy (net48) target alone: add `-p:TargetFrameworks=net48 -p:LangVersion=13`.

The game folder is found from Steam. To set it by hand, create `Directory.Build.props.user` (not committed) with the first `PropertyGroup` of `Directory.Build.props` and your `Bin64` path.

## Load it locally in Pulsar

Pulsar compiles the plugin from this folder, as it does for players.

1. Start Pulsar with `-sources` (for example a shortcut to `%AppData%\Pulsar\Legacy.exe -sources`) and click **Sources**.
2. Under Plugins click **Add Development Folder**, pick this repository's folder and select `GvkShipCamera.xml`.
3. Enable the new entry in the plugin list, set it to Release in its settings and restart the game.

Pulsar's log is `%AppData%\Pulsar\Legacy\info.log`; compile errors show there.
