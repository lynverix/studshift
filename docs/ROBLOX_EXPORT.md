# Roblox Export

## Outputs
1. `.rbxmx` model (XML, written by Studshift): exact collision parts, triggers, clips, water,
   metadata as Attributes. Works offline, no uploads, no scripts.
2. `.glb` visual chunks (≤20,000 triangles per mesh) with textures, for the Studio 3D Importer or
   Open Cloud `Model` upload. (planned)
3. `validation-report.json`, `sections.json`. (`conversion-report.json` exists today.)

A Roblox XML file cannot embed mesh geometry, which is why visuals are a separate output.

## Organization
Map / {Stage N, Bonus N | spatial cells} / {Visual, Collision, Props, Triggers, Clips, Nodraw,
Water, Environment}, plus Skybox and Metadata. Sections are planned (ROADMAP 12).

## Open Cloud (planned, optional)
`x-api-key` from an environment variable only. Upload `Image` and `Model`; cache content hash to
asset ID to avoid duplicates. Limits are in TECHNICAL_RESEARCH.

## StrafesNET part names (from the user)
`Surf` (must be surfed), `Platform` (must be bhopped), `Spawn#` (0 = lobby, default 1),
`Trigger#` (touching sends the player to spawn #), `Teleport#`, `WormholeIn#`/`WormholeOut#`
(rare). Folders are organisational; names are functional.
**Decision (user, tentative: "2 maybe"):** offer automatic StrafesNET naming, including numbered
spawns, triggers and teleports. It relaxes PROMPT.md §2 for names only, so implement it as an
opt-in flag (off by default), never generate scripts, and report every guessed number.

## Upload (from the user)
Open Cloud key with read and write. Two modes: confirm each asset, or upload all.

## Zones (implemented under `--strafesnet-names`)
`MapStart`/`MapFinish` and `Bonus#Start`/`Bonus#Finish` come from Momentum Mod timer triggers
(track 0 = main run), CanCollide false. The `Bonus#Start` form follows the user's 2023 docs quote;
StrafesNET's Rust loader uses `BonusStart#`, so verify in game. Maps without these triggers get a
warning and no zones. The lobby is Spawn0 and stage N is SpawnN.
Bonus spawns take the unused numbers after all others.

## Visual output (`visuals`)
glTF 2.0 with external PNGs (max 1024 px), coordinates in studs, at most 20,000 triangles per mesh.
Unverified in Studio: external texture references, import units, positioning, UV tiling.
Imported MeshParts default to CanCollide true: set Anchored, CanCollide false, CastShadow false.
Importing through Studio's 3D Importer uploads the textures, so replace images first.

## Upload
`upload` bundles 40 meshes per GLB Model upload and sends textures as Image assets. Mesh IDs are not
read back (needs the `legacy-asset:manage` scope); `finish.lua` uses InsertService in the command bar.

## StrafesNET map parts (user quoted the wiki page edited 2023-11-05)
- `u/s` is studs per second: a part's AssemblyLinearVelocity of 30 means 30 u/s.
- `SetVelocity` replaces the velocity on all axes; `Accelerator` is constant acceleration. Neither
  matches Source `basevelocity`. An ordinary part with a velocity is an additive booster
  (`Booster::Velocity` in strafe-project, applied on touch); not in the quoted page.
- `Trigger#`/`Teleport#` never send a player back to a lower spawn; `ForceTrigger#`/
  `ForceTeleport#` do. Studshift uses `ForceTrigger#` for the lobby and near higher spawns; not play tested.
  Without Force, a lower number sends the player to the spawn they are on now (strafe-project, `checkpoint_check`).
- Others: `SpawnAt#`, `Platform`, `Jump#`, `Ladder`, `Bounce`, `Water`, `MapAnticheat`,
  `Button#`/`Interactive#` (scripts).
