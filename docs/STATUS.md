# Status

266 tests pass, 2 skipped, on a machine with CS:S, `.tools/bspsrc` and VTFCmd. Current state and
what is waiting on the user: "Start here" in HANDOFF.md.

`upload` now checks pictures for QR codes and readable links and holds flagged ones back (can miss). The app unticks them instead. Names are also matched, whole words only, against better_profanity's list (`src/Studshift.Cli/badwords`, MIT).

Without the CS:S lighting option, brush meshes are tinted by their average lightmap colour. Not yet seen in Studio.

Optional "CS:S lighting" bakes the lightmaps into vertex colours; seen on surf_nova in Studio. The Studio script
only works signed in as the account that owns the uploaded models (see HANDOFF).

The Studio script sets Lighting and saves `LightingScript` in the model, with CS:S lighting too. Not yet seen in
Studio.

Sky rooms: each sealed part of a map (found from its visibility data) is shown alone through a small client script,
which also lowers the 3D skybox under that part and switches off other rooms' smoke and fire. An older version was
confirmed on surf_aircontrol; this one is not yet seen in Roblox. 3D skyboxes (sky_camera) are enlarged around the map,
and cut away inside it only on maps without sky rooms; ropes, chains and spotlight beams are crossed strips.

Props without baked light are lit from the map's ambient samples and lamps (`BspLight`). Water can become Roblox terrain through a script in the
model. Both 2026-12-27, seen in the app preview only; the terrain itself has not been seen anywhere yet.

## Play test of 2026-12-27
Waiting on the user: check surf_me's sky walls and skybox ground in Roblox after a rebuild and upload.
surf_me stage 2 spawn, a tinted surface and Bonus4Finish: fixed or explained (see HANDOFF), not yet confirmed.

On 2026-12-22 the user confirmed the textured map looks good with the 180-degree
turn in finish.lua. Not separately confirmed: full play test on surf_nova10, water, every
see-through texture.

## Desktop app
`studshift.exe` with no arguments, or a .bsp dropped on it, opens a local page. Data goes to
`Documents\Studshift Maps\<map>`. Upload and Open Use from the page are untried.
Later sections below are in the order they were built.

## Verified by the user
- surf_insects (KSF tier 5) completed in Roblox at 1/14.25 scale; its 72 images and 248 meshes are Open Use.
- surf_nova collision plays well, no bumps, bonuses work (surf_nova6).
- Lighting script looks fine; a single uploaded mesh matched the collision exactly (12, 30, 272).
- `finish.lua` ran: 248 meshes placed, 0 missing (first, backwards-faced upload).

## Not verified
- Prop meshes, cloning and `StudshiftOrigin` placement in Roblox.
- SurfaceAppearance, Glass, UV tiling, texture loading.
- Start-view visibility fix (surf_nova7).

## Implemented
- Map lights, skybox, overlays, decals (none seen in Studio yet).
- Binary `.rbxm` output (not yet opened in Studio); zones from trigger names; `trigger_push`.
- Formats: VPK, VTF, VMT, BSP (incl. LZMA, pakfile, faces, displacements), VMF, PHY.
- `textures export-png`, `material inspect`, `map inspect/decompile` (BSPSource).
- `convert`: collision parts, prop `.phy` collision, zones, spawns, StrafesNET names, lighting.
- `visuals`: glTF + PNG, gallery, replacements, glass tint, displacement visuals.
- Prop visuals: MDL/VVD/VTX, static prop lump, instanced meshes.
- `upload --open-use`: bulk Open Use via Open Cloud (images verified live; meshes need `--mesh-ids`).
- `upload`: ask (with rename) or all, ID cache, `finish.lua`.

## Fixed 2026-12-22 and late 2026-12-21
- BSP faces on the odd plane of a pair were negated twice (4530 of 16632 faced backwards).
- `finish.lua` sets mesh size as well as position.

## Known gaps
- Terrain blends are 4, 8 or 16 fixed steps (not seen in Roblox). Simplified terrain collision is up to 0.25 studs off the drawn ground.
- Animation, scrolling and reflections are not reproduced.
- Many curved-ramp pieces are hollow 0.01 shells; stone and one rock model have no `.phy`.
- No asset safety audit, sections or validation command; not tried on a second PC.
- LZMA-compressed game lump entries are not read.
- 97 of 2254 built VMF brushes on de_dust2 have no BSP brush with the same bounds; unexplained.
- Ctrl+C and BSPSource progress in `convert` untested; only one Steam library exercised.

## Environment
.NET SDK 10.0.405 (per-user, installed early on without asking). No software installed since.
Work is committed in git. `out/` holds generated output.

## App update: folders, lights, materials
- Parts, models and lights are grouped in collapsed folders; picking any part or light zooms to it and flashes it.
- Every part is editable, including ramps and walls. Each light has its own brightness, reach and colour.
- Lights tab preview: 64 nearest lights, no shadows. It is an approximation, not Roblox rendering.
- Unusual VMTs are listed with what Roblox gets instead. New: `$additive`, plain `$color`, `$color2`, Water without `%compilewater`.
- Not reproduced (glow has since been added): texture blending, animation, scrolling, modulate, reflections, distortion.
- The title font loads from Google Fonts and falls back to a Windows font offline.
- 154 tests pass, 2 skipped. Checked in the browser on surf_aircontrol; edits and upload not exercised there.

## App: black theme, floating editor, light clicking
- Lights render per mesh (64 per mesh, spot cones, no shadows, no baking). Click a dot to edit; drag or middle-drag turns.
- Fixed: light colours were lost in parts.json. 155 tests pass, 2 skipped.

## App: editor layout and Roblox-style lighting estimate
- Full-window layout with docked inspector, custom controls, status pill.
- Preview lighting: linear light, map ambient, sky colour, optional sun, lamps. No shadows or tone mapping; Roblox does not publish its light falloff, so the falloff is an estimate.

## Angled boosters
- Boxed triggers are now tilted to the brush: surf_aircontrol max protrusion 40.8 -> 0.55 studs. Not played in game yet.

## Place files and automatic Studio script
- Builds also write .rbxl. "Open in Studio" opens a fresh copy from the map folder places/.
- Optional: a local Studio plugin runs finish.lua when the place opens. Not yet tried in Studio, nor is opening the .rbxl.
- InsertService:LoadAsset needs the model owned by the signed-in account: with an alt key, run the script signed into the alt.

## Particles
- Dust, smoke volumes and stacks, steam, fire, sparks, precipitation and info_particle_system become ParticleEmitters using Roblox built-in textures (`ParticleExport`).
- Approximations: .pcf effects keep one colour and use Roblox pictures, and an effect in no file is guessed from its name; dust mote size and rain/snow density are estimates; smokestack wind is ignored.
- Preview: animated particles on every tab with the 3D view except a single model; amount, size and colour are editable.
- Checked on surf_nova in the preview (31 emitters). Not seen in Studio yet.
- `STUDSHIFT_NO_BROWSER=1` starts the app without opening a browser.

## Glow and camera
- $selfillum and unlitgeneric meshes: the Studio script sets a SurfaceAppearance emissive mask (the picture itself, so bright areas glow) or Neon when untextured. Not tried in Studio; needs the script, so the .rbxl alone does not have it.
- env_sprite and env_glow become a soft additive emitter ("halo") with its own strength and colour; these are in the .rbxl.
- Preview camera: WASD, Q/E, Shift slower, scroll flies towards the pointer, right drag looks around, left and middle drag orbit.

## Water, bloom, colour, field of view
- Water takes each material's own `$fogcolor`, brightened (factor matched by eye to one CS:S shot of surf_nova), and glows. Not specific to any map.
- Preview has a bloom pass for glowing surfaces; the Studio script adds a BloomEffect.
- Paleness: a ColorCorrectionEffect (contrast, saturation; "Color strength" slider) and lower environment diffuse/specular scales. Not yet seen in Studio.
- Preview field of view is 90 as CS:S counts it. CS:S's cyan cast on walls is baked light, reproduced by the "CS:S lighting" option.
