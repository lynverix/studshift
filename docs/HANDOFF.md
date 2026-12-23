# Handoff

## Start here (latest; overrides anything older below)
The app is `dist/studshift/studshift.exe` (rebuild with `scripts/publish.ps1`). 167 tests pass, 2 skipped.
It builds collision, textures, props, lights, sky, water colour, particles, glow, `.rbxm` and `.rbxl`,
with a 3D preview, part editing, upload, Open Use and an optional Studio plugin. All committed.

**Uploading is risky.** The account was warned twice for pictures with off-site links (surf_insects QR
code; surf_nova credits banner with a Twitch link, uploaded from the app). Never retry after a refusal
or switch accounts to get round it. Cleaned copies are in `replacements/` and
`Documents\Studshift Mapseplacements`, which the app uses. The name check cannot see picture
contents, so every picture needs looking at full size. `peposleep` was uploaded from the app although
the user had asked to add it only by hand.

The user has now run upload and the Studio script on surf_nova and calls the result "good enough".
Water was a flat Neon sheet; it is now dimmed and half see-through, not yet seen in Studio.

Suggested next, in order:
1. Warn about links and QR codes by reading the pictures themselves before upload.
2. Cyan cast on walls and overall CS:S look: baked lightmap colour is not reproduced.
3. Not seen or confirmed in Studio: particles, sprite glows, angled boosters, "Color strength".

Also not carried over: texture blending, animation, scrolling, reflections, 3D skybox, sounds.

Working notes: the user has limited usage, so keep checks small. Start test copies with
`STUDSHIFT_NO_BROWSER=1` and a `STUDSHIFT_HOME` under `.research`, and view them in Devin's Browser tab.
The user's own Studshift may be running: never kill it by name; rename the exe to publish beside it.

Everything below is history.

Updated 2026-12-22. Read AGENTS.md, PROMPT.md (authoritative), PROJECT_SPEC, ROADMAP, STATUS first.

## Where we are: textured map confirmed good by the user (2026-12-22)
Open Cloud model uploads store every mesh turned 180 degrees about Y (measured with
`check.lua` on 8 meshes, all exact). Flat walls therefore faced outward and were culled. finish.lua
now applies `CFrame.Angles(0, math.pi, 0)`; regenerated, not yet seen in Studio. No re-upload needed.

Also fixed 2026-12-22: prop visuals (707 props), placement relative to `StudshiftOrigin`
(`out/surf_nova10` on), Open Use for 376 assets (`upload --open-use --mesh-ids`; the key has only
asset-permissions write). Studio log lines are cut near 1,000 characters.

Open: a TexturePack upload rate limit was hit, so some SurfaceAppearance textures may be absent;
46 flat meshes and water unverified in Roblox.

## Desktop app (2026-12-22)
`src/Studshift.Cli/App.cs` + `app.html`: a localhost page that runs the ordinary commands.
Build it with `scripts/publish.ps1` (output `dist/studshift`, BSPSource beside the exe).
It does not apply `--replace`, so the flagged surf_insects `side 2 s` picture must be unticked.
Next: fix the oversized boxed boosters (surf_aircontrol brushes 1434-1437), then particles and glow.

## surf_insects (2026-12-22, not yet tested)
Outputs `out/insects3`, `insects_visuals3`, `insects_upload` (all uploaded; Open Use pending the
mesh IDs). Added: stage start/finish zones, `_start`/`_end` courses, `SetVelocity` for scripted
launches, opened doors and not-solid rotating brushes passable, odd boosters and zones as one box.
**Account moderation warning:** `side 2 s.png` had a QR code (off-site link), asset 89460962588741;
it is replaced by plain yellow. Before any upload, view every texture at full size for QR codes,
links and rude content (thumbnails missed this), and never retry automatically after a refusal.
`--skip "saddam,hic s"` applies to this map.

## surf_techslop (2026-12-22, not yet tested)
Outputs `out/techslop3`, `techslop_visuals3`, `techslop_upload` at scale 1/14.25 (uploaded): at 1/16 a CS:S
72-unit gap is 4.5 studs and the 5-stud StrafesNET player did not fit. Awaiting the user's test. Added: stage 1 start and
"<author>_startzone" courses, name-filtered teleports left unnamed, `NameFilter` for rude names.
Content review before upload: `replacements/puffin/nodouble.alpha.png` removes a slur; the
`madison/` photos of a real person are skipped (`--skip madison`). Review every new map's textures
by eye before uploading. `finish.lua` prints mesh IDs for `--open-use --mesh-ids`.

## Lights, sky, overlays, decals (2026-12-22, not yet seen in Studio)
`convert` adds `Lights` (merged within 8 studs, no shadows; brightness/range approximate).
`visuals` exports the sky (side mapping verified by seam matching), flat overlay quads (22 of 27
on surf_techslop lie in a surface plane) and decals; `finish.lua` adds the Sky under LightingScript.
Outputs: `out/aircontrol4` + `aircontrol_visuals2`, `out/surf_nova18` + `surf_nova_visuals3`.
Sky images of all four maps uploaded and Open Use (2026-12-22); aircontrol and nova finish.lua include them. surf_nova and aircontrol
have no overlays or decals. surf_insects/techslop: ~600 lights (lag unmeasured), `FAKESKIES/*`
materials have no texture.

## Second map: surf_aircontrol (2026-12-22, not yet tested by the user)
`convert` now writes binary `.rbxm` (`--xml` for `.rbxmx`); not yet loaded in Studio.
Outputs: `out/aircontrol3` (collision), `out/aircontrol_visuals1` (uploaded 2026-12-22 with approval, not Open Use:
24 images, 6 models). Added from this map: timer zones from trigger names (momentum triggers win),
`trigger_push` as `Booster` (approximation), bonus zones identical to map zones left out (that bonus
is a speed mode). Open: `models/custom/course.mdl` and three others have no `.phy`; check in play
whether anything there should be solid. surf_insects and surf_techslop are in `porting`, untested.
The user confirmed displacement collision on surf_nova is good.

## Current task (user's order, 2026-12-22)
1. Bonuses 1 and 2 killed the player: fixed in `out/surf_nova14`, awaiting play test. Source renames
   the player (`AddOutput classname`) so filtered teleports let them pass; such teleports are now
   left unnamed (`Studshift_Conditional`), and `AddOutput basevelocity` triggers get a part
   Velocity and are named `Booster` (user: names are required; unverified in the live game).
2. Commit: done (user asked). 3. Collision for displacements and solid props without `.phy`.
4. Particles (surf_nova has no `.pcf`; effects are func_precipitation, env_smokestack, env_fire,
   func_dustmotes entities), then skybox, decals, overlays, water. 5. A second surf map.

Item 3 done, not yet play tested: `out/surf_nova15` adds terrain collision (54 of 122
displacements are solid; the rest are flagged no-collision), 32,214 parts in total. Solid props
without `.phy` are left without collision, as we believe Source does.
User's requirement: the exe must handle maps by itself, including varied VMT shaders and special
files; unsupported content should be reported, not silently dropped.

## User decisions
- Scale 1/16 default, configurable (`--scale`); confirmed by play test.
- Collision = Parts/WedgeParts/CornerWedges only, never Unions. MeshParts visual only:
  CanCollide false, CastShadow false. Parts also CastShadow false.
- Overlaps/bumps between ramps are unacceptable.
- Names: `MapStart`, `MapFinish`, `Bonus#Start`, `Bonus#Finish` (CanCollide false); `Spawn#`,
  `Trigger#`, `Teleport#`, `Surf`, `Platform`. Bonus spawns take any unused number.
- Lighting: a `LightingScript` as in `lighting_plugin.lua` (user OK'd the result).
- Uploads: Open Cloud key from env var `STUDSHIFT_ROBLOX_API_KEY` (never print it), personal
  account. Since 2026-12-22 the user wants map assets uploaded and made Open Use
  without asking each time. Skip `peposleep` until the user adds it via `--ask`.
- Glass: option of Roblox Glass (default) or tinted texture (`--glass`).

## Build, test, run
```
$env:PATH = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:PATH"
$env:STUDSHIFT_SURF_BSP = "C:\Users\lyn\Documents\porting\surf_nova\surf_nova.bsp"
dotnet test
$s = "src\Studshift.Cli\bin\Debug\net10.0\studshift.exe"
& $s convert $env:STUDSHIFT_SURF_BSP --output out\<new> --strafesnet-names
& $s visuals $env:STUDSHIFT_SURF_BSP --output out\surf_nova_visuals --replace replacements --overwrite
& $s upload --visuals out\surf_nova_visuals --output out\surf_nova_upload [--ask|--all] --skip peposleep
```
Never write into the surf_nova folder. `.tools/` holds BSPSource and VTFCmd.
The agent shell truncates long commands: write scripts to `.research/` with the file tool.

## Current outputs
- Collision + lighting: `out/surf_nova10/surf_nova.rbxmx` (not yet seen in Studio).
- Visuals: `out/surf_nova_visuals2` (294 meshes, 46 of them props placed 2066 times).
- Uploaded so far: see `out/surf_nova_upload/uploads.json`. Old `repair.lua` is obsolete.

## After the mesh problem
Displacement collision, skybox, overlays, decals, water, local lights, collision for solid props
without `.phy` (stone1-3, free_rock_01), asset safety audit, sections, validation, packaging.

## Code map
`Studshift.Core`: Formats (incl. `BspFaces`), Assets (`OutputDirectory` is the writer), Imaging,
Tools, Geometry, Roblox (`PartDecomposer`, `CollisionExporter`, `LightingExport`, `VisualExport`,
`Glb`, `OpenCloud`, `MapUpload`). CLI: `Program.cs`.


