# GVK-ShipCamera

Pulsar client plugin for the GV: Deserts of Kharak (GVK) server: a third-person ship camera for planets that can look up at aircraft without jamming under the hull (hub issue GV-Server-Mods/GVK-Settings#791). Shown in Pulsar as "Rover Camera"; being released on PluginHub (owner, 2026-12-06), with in-game checks in the GVK wiki's Season 11 test runbook, Session K.

## Agent skills

### Required skills

Load skills with the Skill tool before you read or edit what they cover, in every task, follow-ups included.

Baseline, loaded first for any task here (skip it for typos, README, CI or git housekeeping):
- `se-dev-plugin`: the plugin's C# code, Harmony patches and Pulsar loading (it points to `se-dev-plugin-guide` for manifest, dev folders and PluginHub).

Triggers, loaded only when your task hits them:
- When you patch game methods, rebuild after a Keen update, or need a game signature or behavior, load `se-dev-game-code`.
- When you touch WeaponCore interplay (reticle, click-to-target, manual turret aim, key combos), load `se-dev-weaponcore`.
- When you write player-facing text (PluginHub description, README for players, release notes), load `elements-of-style`.
- When you edit AGENTS.md or CLAUDE.md, load `writing-for-agents`.

## Layout

- `ClientPlugin/`: the only folder Pulsar compiles (`SourceDirectories` in `GvkShipCamera.xml`). `ShipCamera.cs` drives the camera, `Patches/CameraPatches.cs` holds the Harmony patches, `CameraMath.cs` is pure math, `Config.cs` holds every tuning number.
- `Settings/` and `Tools/` under `ClientPlugin/` are the CometWorks client plugin template's code; leave them as the template ships them.
- `Tests/`: xUnit tests for `CameraMath.cs` (linked, not copied). Keep game calls out of `CameraMath.cs` so they stay testable.

## Build and test

- Build: `dotnet build ClientPlugin/ClientPlugin.csproj -c Release`. The template targets net48 and net10.0 with C# 14; on a PC with only the .NET 9 SDK add `-p:TargetFrameworks=net48 -p:LangVersion=13`, and keep the code C# 13 compatible.
- Tests: `dotnet test Tests/GvkShipCamera.Tests.csproj`.
- In-game checks live in the GVK wiki's Season 11 test runbook (backlog part); add an entry there for behavior the unit tests cannot reach.
