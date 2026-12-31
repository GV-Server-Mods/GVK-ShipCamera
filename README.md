<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Docs/design/artwork/banner-dark.png">
  <img alt="SE Rover Camera, a Pulsar plugin: third-person ship camera that looks up past your hull, not into it." src="Docs/design/artwork/banner-light.png">
</picture>

# Rover Camera
Pulsar client plugin: ship camera that can look up at aircraft without jamming under the hull. It works in any cockpit, rovers and aircraft alike, and in space. The repository and code keep the name GVK-ShipCamera.

Made for the GV: Deserts of Kharak server, and works on any server. The vanilla third-person camera orbits the cockpit, and when the ground blocks that orbit it pulls in under the hull. This plugin replaces that camera while you pilot a cockpit in third person.

## What it does

- **Up is opposite gravity on planets, and the ship's up in space.** Up switches in one smooth one-second turn, keeping the view direction: to gravity's up once gravity stays at 0.25 g or more for half a second, and back to the ship's up once it stays at 0.05 g or less. In between, the camera keeps the up it had, so skimming the gravity edge doesn't switch back and forth. In space the camera rolls with the ship, as vanilla does. The camera orbits a pivot above your grid's centre of mass, set as a proportion of the way to the top of the grid (subgrids included): 100%, the top, by default. The top is the roof as the cockpit sees it, so rolling a wide plane or pitching a long ship doesn't move the pivot. The camera stays level when the hull pitches or rolls.
- **Looking up**, the camera swings down around the pivot. High in the air it keeps going, under the hull if you look far enough up. The view tilts further than the camera swings (look-up framing), so your grid sits low on screen and you look past it, not at its belly.
- **The ground is a floor, and so is a deck.** Near the ground the camera stops at the ground plus a margin, measured from the terrain under it or whatever lies straight below the camera (a carrier deck, rock, dug terrain; your own grids don't count, and in space "below" is the ship's down), and holds there while only the view tilts up: you see the sky, not your hull. The look-up blend angle sets how gently it eases into that stop. It never climbs back up or slides in under the hull. Other grids and rock walls pull the camera in, as in vanilla. Grids docked by connector or locked by landing gear don't, unless they are static (a base or station) or, with **Only pass through smaller attached grids** on (the default), larger than your vehicle, such as a carrier you are parked on (its turrets and doors count as part of it). Ships docked at the same station as you aren't attached to you, so they still block. Attached grids also stay out of the orbit's size.
- **Optional position lag; the view never lags.** Off by default. When set, the lag runs with the ship, so a fast ship isn't trailed.
- **Steady framing.** The vehicle's measured size is smoothed over about half a second, so wheel chatter under hard acceleration doesn't shake the camera in and out; a turret or rotor swing eases into the framing over the same time.
- **Alt + scroll zooms**, in multiples of the grid's size, so a rover and a carrier both frame well. The scroll wheel alone stays with WeaponCore, which cycles targets with it.
- **Vanilla elsewhere:** in first person, at turret controls, in camera blocks and in spectator view, including spectator locked onto a grid.
- **Other plugins:** No Forced Camera Zoom changes the same vanilla camera, so it has no effect while this camera drives a cockpit; it still works everywhere else.

The cockpit stays the game's camera controller, so WeaponCore's reticle, click-to-target and manual turret aim keep working and aim where the camera looks.

## Camera types

**Camera type** in Settings picks how the camera holds its up.

- **Rover** (default): everything this page describes. On planets the camera keeps gravity's up, so the horizon stays level, and turns to the ship's up only for a loop (see Loops).
- **Plane**: a chase camera for aircraft. The camera keeps the ship's up on planets as well as in space: it banks with the plane, follows its heading, trails a pull by a tenth of a second's turn and catches up, and stays behind the plane through loops, rolls, split-Ss and knife edges with no switch of view. It circles a point a quarter of the way from the centre of mass to the roof (**Plane: pivot level**, 25%) and looks along the flight line from 7° above it (**Plane: chase angle**, -7°), so the plane sits just below the middle of the screen with the way ahead clear above it. Look-up framing is off. Inverted view and its label, and the bank hold, never run; the Inverted view settings are ignored. With camera-relative steering on (free look on Alt), the mouse steers by the picture: mouse up moves the nose straight up the screen and mouse right moves it straight right, at any roll lag and bank share. At 100% bank share and no roll lag the picture's axes are the plane's own, as in vanilla. With **Camera-relative steering** Off, and always for keys and gamepad, the plane turns about its own axes. Free look on Alt, Return to center, zoom, the ground floor, the collision cast and the steady framing work as in the rover camera.

Two settings calm the plane camera's roll. They change only how the picture rolls, never where the camera looks; the mouse follows the picture.

- **Plane: roll lag** (0.2 s): how late the camera banks after the plane. A steady roll leaves the picture that many seconds behind, and it settles without swinging past the plane (within a degree 0.23 s after a roll stops at 0.2 s, 1.1 s at 0.6 s). It never falls more than about 45° behind: a fast roll stiffens the follow. 0 banks with the plane at once. The lag follows only the plane's roll, never your free look: looking around on Alt, straight up or down included, doesn't tilt the picture. The mouse turns with the picture, so a pull-up made during a roll still goes up the screen; while the picture catches up after a roll, so do the mouse's axes (up to 17° behind the wings at 0.2 s in a 90°-a-second roll). A flight assist's mouse aim turns with the picture too under camera-relative steering, so any roll lag works with it. With steering in the plane's own axes (Off, or On Unless Gyro Override while a flight assist flies), keep it low or at 0: the script rolls the plane on its own, and the lag tilts the view against the plane's controls while it does (up to 7° at 0.2 s).
- **Plane: bank share** (50%): how much of the plane's bank, measured against the horizon, the camera copies; lower is calmer. At 75% a 60° turn shows 45° on screen; 0% keeps the horizon level. The mouse steers by the picture at every share, so a pull-up always goes up the screen: at 100% it tightens a banked turn, and the lower the share, the more it climbs toward the sky instead (in a 60° bank, half the pull climbs at 100% and nearly all of it at 0%). It works on planets only: in space there is no horizon, so the camera copies the whole bank. It fades to the whole bank as the view nears straight up or down (from 40° to 85° above or below the horizon) and as the plane rolls from 45° of bank to upside down, so loops, split-Ss, knife edges and climbs never flip. Moving the free look through that fade eases the change over a fraction of a second, so the picture never jerks. Through that fade the picture rolls faster than the plane: up to 1.35 times at 75%, 1.7 at 50% and 2.2 at 0%.
- **Flight assist scripts.** A script that flies the plane through gyro override reads the mouse after the plugin hands it on. WW2-WitM Flight Assist's mouse aim (version 1.4) moves an aim point by it and takes roll from Q and E only. With **Camera-relative steering** at **Always On**, the default, the aim point moves the way the mouse moves on screen at any bank share and roll lag, and the plugin's roll never reaches the plane. With **On Unless Gyro Override** or **Off**, the mouse moves the aim point in the plane's own axes while the script flies, and those match the picture only at bank share 100%, so keep bank share at 100% with either. Lower, the aim point moves off the mouse's direction on screen by the part of the bank the picture leaves out (all of it at 0%).

Roll lag 0 and bank share 100% are the plane camera without them. A change of either eases over about a second.

**Plane: speed pull-back** (0%, off): at speed the camera sits farther back, so the plane and the way ahead stay in view. The setting is how much farther at the world's top speed for the grid's size (the server's small or large ship speed limit, 100 m/s in an unmodded world), as a share of the camera's distance, from 0 to 50%: at top speed a camera 24 m back sits 30 m back at 25% and 36 m back at 50%. Nothing happens below a quarter of the top speed; from there it grows on an S-curve to the full share at top speed (at half the top speed: 25.6 m at 25%, 27.1 m at 50%). Speed is measured in the world's frame, which on a planet is the planet's. The distance eases toward its target over a second or two (63% of a sudden change in 1.1 s, 90% in 1.9 s), so a boost or a stall never jerks the camera. It adds to the zoom and can go past **Farthest zoom**, but never past 1.5 times the zoom's distance, and the pull-back never takes the camera past 120 m. The ground floor and the collision cast work at the larger distance. Only the distance changes: where the camera looks, the aim and the steering are the same. It works in the plane camera only.

Switching the type while seated eases: the view turns between the level camera and the ship camera as it does for a loop (one second, a little longer with a big roll to make), and the pivot and chase angle ease over the same second. Nothing flips. Switched to Plane during a loop, the INVERTED VIEW label fades out over a second.

## Cockpit tags

A builder can set the camera for a vehicle in its cockpit's **Custom Data**, so a plane flies with the plane camera and a rover with the rover camera without each player changing settings.

The easy way: set the camera up the way you like it in Settings, sit in the cockpit, and press **Save to this cockpit** at the bottom of Settings. It writes your own settings as the section below, with every key in the table, and replaces only an existing section of its own; everything else in the Custom Data, such as a script's own section, stays as it was, byte for byte. Not seated, in a seat whose terminal settings you can't change (another faction's cockpit, or a passenger seat on its grid), or with its Custom Data too full, it copies the section to the clipboard instead, to paste into a cockpit's Custom Data later.

By hand, paste this into the cockpit's Custom Data and keep the lines you want:

```ini
[Rover/Plane Camera]
profile=plane
inverted=off
noseup=70
nosedown=65
zoom=2-6
lag=0.1
look=-45,80
rolllag=0.1
bank=50
pullback=25
```

| Key | Value | Sets |
|---|---|---|
| `profile` | `rover` or `plane` | Camera type |
| `inverted` | `on` or `off` | Inverted view |
| `noseup` | degrees, 57 to 89 | Inverted view: nose-up angle |
| `nosedown` | degrees, 57 to 82 | Inverted view: nose-down angle |
| `zoom` | closest-farthest, such as `2-6` | Closest zoom (0.5 to 5) and Farthest zoom (2 to 20) |
| `lag` | seconds, 0 to 1 | Position lag, but only lower than the player's own |
| `look` | down,up, such as `-45,80` | Look down limit (-89 to 0) and Look up limit (0 to 89) |
| `rolllag` | seconds, 0 to 0.6 | Plane: roll lag, but only lower than the player's own |
| `bank` | percent, 0 to 100 (`50` or `50%`) | Plane: bank share, but only lower than the player's own |
| `pullback` | percent, 0 to 50 (`30` or `30%`) | Plane: speed pull-back, but only lower than the player's own |

- The header names the two profiles you can type. Section name, keys and words such as `plane` and `on` are read in any capital letters (`[ROVER/PLANE CAMERA]`, `Profile=PLANE`, `Inverted=On`), and spaces around the slash are fine. The older names `[ShipCamera]` and `[RoverCamera]` still work.
- The section sits beside other sections, such as a programmable block script's; only this one is read, up to the next `[section]` or a `---` line. Lines starting with `;` are comments; `#` works too, but a script that reads the whole Custom Data with the game's INI reader stops at a `#` line, so use `;`.
- Values outside a setting's range are pulled in to its slider's range. A key the plugin doesn't know, or a value it can't read, is skipped; a red note names the first one, once per cockpit until its Custom Data changes.
- Tags never change a player's controls: the mouse mode, the `/` key, Vanilla and camera-relative steering stay the player's. Position lag, roll lag, bank share and speed pull-back can be lowered but never raised past the player's setting, so a vehicle can't make anyone motion sick. With the 50% default, `bank=50` or higher changes nothing for a player who kept it, and a lower value lowers it. Every setting a tag doesn't set is the player's.
- The plugin reads the seat you sit in. A seat without the section (a passenger seat, say) uses the tags of the cockpit flying the grid, or of the grid's Main Cockpit while nobody flies it, so one tagged main cockpit covers the whole vehicle. Passenger seats still use mouse on camera. Remote control is not driven by the plugin, so its tags do nothing.
- Sitting in a tagged cockpit shows a note such as **Rover Camera: plane profile (cockpit)**. An edit while you sit, by hand or by a programmable block, applies within a second; a change of profile eases over one second, as switching Camera type does.
- **Use cockpit tags** in Settings (on by default) turns all this off: your own settings everywhere.

## Mouse modes

Press **`/`** while piloting in third person to cycle the modes: free look on Alt, mouse on camera, vanilla, and back to free look on Alt. A note on screen shows the new mode. A seat that isn't flying the ship (a passenger seat, or a cockpit while another one has control) uses mouse on camera, since its mouse can't steer, or vanilla if you pick it; there `/` switches between those two, and your chosen mode is kept for when you fly.

| Mode | Mouse | Camera |
|---|---|---|
| Free look on Alt (default) | Flies the ship relative to the camera: left and right turn about the camera's up (gravity's up on planets), up and down pitch the nose about the ship's right laid level (so a pull-up in a hard turn stays a pull-up while the camera catches up), even when the hull is rolled or upside down. In the plane camera it steers by the picture: up and down move the nose up and down the screen, left and right across it. Hold Alt to aim the camera instead. | Follows the hull's heading; while Alt is held its heading is fixed in the world. |
| Mouse on camera | Only aims the camera. The plugin keeps it from the gyros, so this works with gyros on. Keys and gamepad still rotate the ship. | Heading fixed in the world: turning the hull doesn't swing it. |
| Vanilla | Flies the ship as in the unmodded game. | The game's own third-person camera. The plugin changes nothing until you press `/` again. |

**Gyro override.** Some scripts and mods fly the ship themselves by turning on a gyro's **Override** and reading your mouse and roll keys; flight assists are an example. **Always On**, the default **Camera-relative steering** choice, keeps camera-relative steering while Override is on, which suits WW2-WitM Flight Assist's mouse aim. For a script that reads the mouse and roll keys in the ship's own axes, pick **On Unless Gyro Override**: camera-relative steering then switches off while any working gyro on the ship has Override on, so the mouse works as in vanilla and the plugin adds no roll the script didn't ask for. It returns as soon as Override is off. Mouse on camera still keeps the mouse off the cockpit, since that is what the mode is for. For a script that still misbehaves, use Vanilla mode.

**Mods that turn the view.** Some mods turn your view with the mouse themselves, such as WW2-WitM Flight Assist's **Free look only**, which flies on the keyboard. In free look on Alt the camera treats this as Alt held: the mouse looks around in third person and camera-relative steering pauses. Half a second after the mouse stops, the camera follows the ship's turns again and, with **Return to center** on, swings back behind it. Arrow keys and the right stick turn the view the same way when the mod hands them to the view, as Flight Assist does. Use free look on Alt for this: mouse on camera looks around too, but its camera doesn't follow the ship's turns.

**Holding the bank.** On a planet, camera-relative steering keeps the wings at the bank they had when the mouse turn began, through the turn and for about half a second after it, so a fast flick mixing pitch and yaw no longer leaves the ship rolled. It works with each ship's gyro strength and never uses more than 80% of the roll. Q/E roll and key or gamepad steering take over the bank as before. Looking around with Alt or switching to first person ends the hold, so a roll you make meanwhile stays.

Free look on Alt follows the hull because the mouse steers the hull there; mouse on camera stays world-fixed. Keys and gamepad always steer in the hull's own axes.

**Loops.** In free look on Alt on a planet, once the nose passes the nose-up angle (75° by default) above the horizon or the nose-down angle (60°) below it (pulling into a loop, diving, or a split-S), or comes within 15° of that angle while the plane is tilted more than 90° from upright (a loop or split-S flown with some bank; never under 57°), the camera turns smoothly to the ship's up over one second, as in space, and is settled behind the plane about a second after the switch, and follows the plane over the top instead of spinning round it. On the ship's up, here and in space, the camera's pitch trails a pull by a tenth of a second's turn (9° at 90° a second) and catches up when the pull stops; the roll stays locked to the plane. That is the same as its yaw trails a turn, and its pitch trails the nose on a level horizon. During that turn the level view holds the heading it had when the loop started and blends into the view behind the ship, easing in and out, so nothing flips or jumps. The camera's place round the plane (its height, and how far look-up framing drops it) eases over a second and a half instead, so it settles gently even at full framing; in steady flight it sits where it always did. A split-S has to roll the picture upright as well; that roll speeds up gently, runs steady and slows gently to a stop, about two seconds in all (1.9), and it always finishes before the camera turns back to gravity's up. Near straight up or down, the level view follows the line of the wings rather than the nose's direction across the ground, which swings round with any bank. The mouse's steering axes turn with the camera, so pulling back keeps pulling the nose up. Holding Alt during the turn aims the view with the mouse as usual while the blend carries on. The camera keeps the ship's up while the plane stays inverted after the loop, and turns back to gravity's up as soon as the plane is upright again (rolled under 80°, nose 10° under its angle: 65° up or 50° down by default). While the camera uses the ship's up for a loop, an amber **INVERTED VIEW** label shows under the altitude readout below the crosshair; it fades in and out with the camera's turn. Rolling alone never switches it: a barrel roll, inverted flight reached by rolling, a banked turn or a knife-edge keeps the level horizon, and so does a rover on a slope or on its roof. A rover heading down a slope steeper than the nose-down angle switches too.

**Inverted view** in Settings turns all this off: the camera then keeps gravity's up and swings round at the top of a loop and the bottom of a split-S, as a level camera must. Turned off during a loop, it takes effect once that loop ends. **Inverted view: nose-up angle** (57° to 89°) and **nose-down angle** (57° to 82°) set where it switches. Neither goes under 57°: a wide barrel roll (a slow roll with a hard pull) lifts or drops the nose to 54° while upside down, and 57° keeps it on the level horizon. The nose-down angle stops at 82°: a dive at 85° would then never switch, and the level camera turns round abruptly at the bottom. The nose-down default used to be 75°; it is now 60°, so dives and split-Ss switch earlier.

**Limits.** Fast aircraft maneuvers such as a split-S are outside what the rover camera is tuned for; fly aircraft with the Plane camera type.

`/` is unbound in vanilla and in WeaponCore, which uses Alt, Ctrl, Shift, R, Middle mouse, NumPad0, Decimal and Page Up/Down. Rebind it with **Mouse mode key** in Settings.

## Tuning

Open Pulsar's plugin list, select **Rover Camera** and click **Settings**. **Reset to defaults** at the bottom puts every setting back. **Camera-relative steering** is one choice for free look on Alt: **Off** (the mouse turns the ship in its own axes, as in vanilla), **Always On** (the default), or **On Unless Gyro Override** (camera-relative, but as in vanilla while any gyro on the ship has Override on; see Gyro override above). **Return to center** (on by default) swings the camera back behind the ship when you release Alt; off, the camera keeps the angle you left it at and turns with the ship. Every number lives in `ClientPlugin/Config.cs`:

Each setting's tooltip in game says what raising and lowering it does.

The look limits are soft: the view slows over the last 12° before a limit instead of stopping dead there, and never moves past it. This holds for free look, for the chase and in a loop; if the turn into or out of a loop leaves the view past a limit, the chase brings it back instead of snapping it.

Pivot level, Look-up framing, Chase angle and the Inverted view settings apply to the rover camera; the plane camera has its own five at the end: pivot level, chase angle, roll lag, bank share and speed pull-back.

| Setting | Default | Higher | Lower |
|---|---|---|---|
| Camera type | Rover | | Plane: the ship's up everywhere (see Camera types) |
| Use cockpit tags | on | | off: cockpit tags are ignored (see Cockpit tags) |
| Pivot level | 100% | camera looks down on your vehicle; 150% is half its height above the roof | camera level with your vehicle; 0% is the centre of mass |
| Ground floor | 2.5 m | camera stays clear of rocks and bumps | camera looks up from closer to the ground |
| Look down limit | -60° | | look further down, to -89° |
| Look up limit | 85° | look further up, to 89° | |
| Look-up blend | 30° (the maximum) | smoother change as the view tilts past level and as the camera settles on the ground floor | sharper; 0° turns a sudden corner |
| Look-up framing | 20° | looking up, your vehicle sits lower on screen | your vehicle stays nearer the middle; 0° is centred |
| Position lag | 0 s | looser, floatier follow | tighter; 0 is locked to your vehicle (off by default: lag caused motion sickness) |
| Ellipse shape | 50% | camera closer at the sides of a long vehicle (World of Warships style); 100% follows its proportions | rounder orbit; 0% is a circle |
| Closest zoom | 1.5x | | Alt+scroll zooms in closer |
| Farthest zoom | 8x | Alt+scroll zooms out farther | |
| Chase angle | -15° | free look on Alt: camera level with your vehicle; above 0° it looks up | camera higher, looking down on your vehicle |
| Inverted view | on | | off: gravity's up always; the camera swings round at the top of a loop |
| Inverted view: nose-up angle | 75° | keeps the level camera longer in a climb, to 89° | switches earlier in a climb, down to 57° |
| Inverted view: nose-down angle | 60° (75° before) | keeps the level camera longer in a dive, to 82° | switches earlier in a dive or a split-S, down to 57° |
| Plane: pivot level | 25% | the plane sits lower on screen; 100% is the roof, 150% half its height above it | the plane is centred; 0% is the centre of mass |
| Plane: chase angle | -7° | camera level with the flight line, where the plane hides the way ahead; above 0° it looks up | camera higher, looking down on the plane |
| Plane: roll lag | 0.2 s | the picture banks in later and softer after a roll, to 0.6 s | banks with the plane sooner; 0 is at once |
| Plane: bank share | 50% | the picture banks more with the plane; 100% is the whole bank (keep it there when the mouse steers in the plane's own axes) | calmer, the horizon nearer level, and a pull-up climbs more than it turns; 0% keeps it level |
| Plane: speed pull-back | 0% (off) | the camera sits farther back at speed: 50% (the most) is 1.5 times as far at top speed | nearer at speed; 0% is off |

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

## Bugs and license

Report bugs in this repository's [issues](https://github.com/GV-Server-Mods/GVK-ShipCamera/issues). The plugin is under the [MIT License](LICENSE).
