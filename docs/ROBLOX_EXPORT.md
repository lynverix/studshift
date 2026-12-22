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
warning and no zones. Bonus spawns take any unused number: they are numbered after all others.

## Visual output (`visuals`)
glTF 2.0 with external PNGs (max 1024 px), coordinates in studs, at most 20,000 triangles per mesh.
Unverified in Studio: external texture references, import units, positioning, UV tiling.
Imported MeshParts default to CanCollide true: set Anchored, CanCollide false, CastShadow false.
Importing through Studio's 3D Importer uploads the textures, so replace images first.

## Upload
`upload` bundles 40 meshes per GLB Model upload and sends textures as Image assets. Mesh IDs are not
read back (needs the `legacy-asset:manage` scope); `finish.lua` uses InsertService in the command bar.
