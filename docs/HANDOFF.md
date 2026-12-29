# Handoff

## Start here (latest; overrides anything older below)

Pre-release v0.1.0-beta: `scripts/release.ps1 -Version <v>` makes `dist/studshift-<v>-win-x64.zip`. The user uploads
it on GitHub (tick pre-release) after testing in Studio. The ZIP was run from a temp folder on this PC only; no other
PC. README and tutorial link to the releases page, which is empty until then.

Water of another color than blue (hue from the material's $fogcolor) now keeps that color, dark, for meshes and terrain
water; blue water is unchanged, and grey fog gives the usual blue. Terrain water has one color, from the largest water.
Tests 266 pass, 2 skipped. surf_joutsenlaulu (190 MB, builds: 1020 meshes) has brown water (fog 50 40 25); the user
expects green, so ask for a CS:S screenshot. Not seen in Roblox. docs/TUTORIAL.md has alt and main account paths;
its Roblox dashboard and Studio steps have not been walked through.

README.md and docs/TUTORIAL.md added 2026-12-28; update them when the page or build changes. The user will test the
blending and terrain changes in Studio later.

### Terrain blending and fewer terrain parts, 2026-12-28 (tests 265 pass, 2 skipped; new exe published; committed, not pushed)
- Blending (`TextureBlend`): 4, 8 (default) or 16 steps (`--blend-steps`), with the in-between steps as separate
  pictures (default) or one shared grid per material (`--shared-blend`). Both are in the app page with warnings and a
  live preview (the preview writes pictures when the map has blends). **Not seen in Roblox.**
  Meshes at 4/8/16: surf_me separate 593/673/828, shared 565/566/567; surf_shodan 275/293/329, shared 265.
  Shared is visibly blurrier up close (512, 341, 256 px per step). surf_nova makes no blend pictures because every
  blend value in its BSP is 0. Comparison pictures: `.research/terrain/sheets.py`.
- Terrain collision: `TerrainSimplify` removes vertices where the ground stays within 0.25 studs
  (`convert --terrain-tolerance`, 0 to 2; no control in the app page), keeps outlines, and holds surf slopes to 0.02.
  Terrain triangles wholly inside solid brushes are dropped. **Not seen or played in Roblox.**
- Parts before and after: surf_sirius 57,256 to 52,641 (0.5 and 1 studs gave 50,349 and 45,783, without the buried
  drop); surf_nova 26,148 to 21,852; surf_me 24,942 to 24,608; surf_shodan 20,304 to 20,104.
- Little more is possible on surf_sirius: its ground is very uneven, and a triangle that is not right-angled needs
  two wedges.

### First new maps, 2026-12-28 (tests 255 pass, 2 skipped; new exe published; committed and pushed)
- surf_shodan: `main_start`/`main_end` were not zones; fixed. Three prop .phy files missing.
- surf_sirius (user skipped it): 57,256 parts, 40,447 of them displacement terrain. Six FAKESKY/whale materials without
  $basetexture, `trigger_teleport_relative` (3) unsupported. The func_lod "left out" note was false; fixed.
- surf_ameliorate (CS:GO, test build in `.research/ameliorate`): 12,439 parts. Without CS:GO: no sky, several materials,
  8 of 14 props.

- surf_shodan `/b` failed: bonus starts are `trigger_multiple` b1..b10 around destinations of the same name. Now
  `Bonus#Start` (8 of 10; b8 and b9 have no such trigger). The map has no bonus end zones at all. 255 tests pass.

### Course folders in the page, and map credits, 2026-12-28 (247 tests pass, 2 skipped; published; committed and pushed)
The user's "dropdowns" meant the page's Map and parts lists: Start and finish, Teleports and Triggers now have a folder per
course. New `MapCredits`: the app looks the creator up by BSP name on ksf.surf (map page, "made by"), then Momentum Mod,
caches `upload/credits.json`, and `convert` adds StringValues `DisplayName` and `Creator` to the model. Both can be typed
over on the page. CLI `convert` does no lookup; it takes `--creator` / `--display-name`. Checked live on six maps.
The KSF page is not an API, so a redesign there would break it. Page not yet seen in a browser.

### Water settings, 2026-12-28 (tests pass 245, 2 skipped; new exe published; committed and pushed)
`SkyRooms` no longer sets water colour, transparency or reflectance: `TerrainWaterScript` is the only place, so the user can
edit it. Its colour is their Color3.fromRGB(66, 94, 118), reflectance 0. They want settings easy to find and edit.

### Trigger folders, 2026-12-28 (tests pass 245, 2 skipped; not seen in Roblox; not committed)
`Triggers` now has a folder per course (`Map`, `Bonus#`, `Stage#`, `Lobby`): its start and finish, and the Trigger# that
lead to its spawn. The user confirmed the fewer-parts build in game (load about 10 s to 3 s) and the alt account is dealt with.
Beam water test scrapped by the user (2026-12-28). Terrain water stays; surf_me played fine.
2026-12-28: pushed to https://github.com/lynverix/studshift (public, user's choice); `master` tracks origin.
Next: surf_shodan, built with no manual fixes, to find and then add what is unsupported.

### Fewer collision parts, 2026-12-27 (committed 6a42af4)
surf_me 42,745 to 24,942 parts. Looser angles for rounded brushes (within 0.01 studs); regular prisms as strips;
upright pillars of 12+ sides as one cylinder (within 0.15 studs; the user asked for built-in shapes, so cylinders are now
allowed; StrafesNET's source builds them as 24-gons); `HiddenFaces` drops brushes and shell faces buried in other solid
brushes; `PartMerger` joins touching blocks of equal cross-section (their Source_* attributes are those of one of them).
A sampled check of 413,000 exposed points on surf_me's brushes found none missing. 244 tests pass, 2 skipped.
Still possible: the 579 shell brushes, triggers, finish rings. The app preview draws cylinders as boxes.

### Skyboxes, 2026-12-27 (built and unit tested; not yet seen in Roblox)
The user's four 13:1x screenshots: other stages showed above each stage, and the 3D skybox ground had holes.
- **Cause 1:** `SkyRooms` kept only rooms whose bounds overlapped nothing, so most stages were not rooms. It now takes
  every group of clusters that see each other and nothing else, and finds the camera's room with the BSP tree
  (`SkyRoomTree`, pruned to the planes that separate rooms). surf_me: 11 rooms; every stage teleport is in its own,
  except tele5, which shares the hub's (CS:S sees them together).
- **Cause 2:** the enlarged scenery was cut wherever the map is (`OutsideMap`). With rooms it is left whole, and the client
  script lowers it by the camera room's `RoomDrops` (surf_me: up to 839 studs). Maps without rooms are still cut.
  The app preview uses the largest drop. In Studio edit mode the ground still runs through the stages; press Play.
- The script also switches off smoke and fire of other rooms. Lights of other rooms are left on.
- To apply: rebuild in the app (materials-v27), upload the changed models and Open Use them, rebuild the place.
  surf_me goes from 511 to 574 meshes. The new exe is published.
- Committed 2026-12-27, not pushed. User: 60 fps went away after rejoining. Far-off terrain water turns solid white,
  which they dislike; open.
- User, 2026-12-27: surf_me skybox "is better". Open: sometimes the current stage's first part is visible (screenshot to come). Terrain water cannot be hidden by the sky script and turns solid blue far away (Roblox renders water transparency only close up); advised unticking it (no upload needed).
- Sky script now also keeps only the camera room's terrain water (client side) and makes it white and clear, a try
  against far-off water turning blue. `surf_me_sky_script.lua` in the root pastes it into a built place. Not seen in Roblox.
  Hiding sections within one stage would need meshes split by per-cluster visibility (rebuild and upload); asked first.
- User: water blue up close, game at 60 fps (their max 240) after pasting; reflectance set to 0, cause of fps unknown. Open:
  R put them in the air beside the spawn box: StrafesNET restarts at the middle of MapStart. Start parts are now centred on
  their course's spawn (front edge kept). At spawn height R put the user inside CS:S's anti-speed box and they fell to
  death, so the middle now goes 6 studs over the floor, under the box: surf_me MapStart at -798.9, -54, 192.
  **Confirmed by the user 2026-12-27:** 8-stud slabs on the floor work. Reaching under the floor put them below it (how the
  live game picks the spot is not known). The exporter now builds starts that way; a higher platform inside a start is
  no longer covered.
- Alt accounts: "Open in Studio" opens with whatever account Windows-launched Studio picks; no documented argument chooses
  one. Added "Copy place path" (Ctrl+O in the alt's Studio window). Copy place path opens on the alt (user, 2026-12-27). Still to try, remind the user: (2) switch Studio to the alt, close all, Open in Studio; (3) remove the main from Studio's account menu.
- **Next:** the user checks it in Roblox; then fewer collision parts while staying very accurate.

Updated 2026-12-27. The app is `dist/studshift/studshift.exe` (rebuild with `scripts/publish.ps1`).
236 tests pass, 2 skipped. Earlier work is committed (not pushed); the fixes just below are not committed.

### After the user's surf_me test, 2026-12-27 (fixed, not yet seen in Roblox)
The user: everything else was fine; water untested and accepted as it is.
- **Stuck at stage 2:** tele2 sits in CS:S's anti-speed box (open below, about 3 studs inside). The user's `edits.json` had
  `Spawn2` set to Collides, so the player stood in it. No code change: untick it and rebuild.
- **Untinted stage 5 surface:** `$color` materials (BUMPY_WALL_02) got a SurfaceAppearance, which ignores vertex colours.
  With CS:S lighting the tint now goes into the vertex colours. See-through and glowing meshes still use SurfaceAppearance.
- **Bonus4Finish, Bonus3Finish, MapFinish:** boxes reached over the hole a finish frames. A finish is now never joined or
  boxed: it keeps its exact shape as several parts with one name. Assumes StrafesNET takes that (its validator lists no
  duplicate-finish check). Starts still become one box.
- **Lighting and fog panel** (Lights tab, `Edits.Lighting`, `LightingExport.Edited`): live preview; saved into
  LightingScript and the place on rebuild. `convert --baked-light` puts the flat CS:S values in the script and the Studio
  script then keeps them. Fog and ambient seen in the app preview; not seen in Studio.
- "Color strength" is disabled with CS:S lighting, because the Studio script removes that effect.
- **Fog is off by default** (user). Ticking it uses the map's colour and distances, with the end pushed out by
  `fogmaxdensity` (surf_me: .2, so 2,000 studs becomes 10,000). The user wants to work on the skybox next (2026-12-28).
- Maps rebuild once (materials-v26); surf_me's bumpy_wall_02 models upload again.
- **Next, user's order:** (1) sky walls (done above); (2) fewer collision parts while staying very accurate.

### Latest, 2026-12-27 (seen in the app preview only, not in Studio or StrafesNET)
Maps rebuild once (materials-v23) and their prop models upload again.
- **Props were not shaded: fixed.** CS:S's baked light for props is a `.vhv` file per prop; surf_me, surf_insects and surf_aircontrol have none,
  so props stayed white. They now get what CS:S works out itself (`BspLight`): the leaf's ambient samples plus the lamps and sun that reach them.
  Ambient samples are already 0 to 1 (lightmaps are divided by 255), and their 16-bit start index wraps on surf_me. Both were checked against the
  walls around them. Displacements and brush entities do not block the light. Copies of a model share a mesh only when their light is alike
  (`PropVisuals.Alike`, at most 8 groups), so there are more meshes: surf_nova 450, surf_garden 878. Garden's preview takes about 64 s (was 56).
  The light needs "CS:S lighting" on, and then shows in every tab.
- **Water as Roblox terrain** (Map tab, off by default; `convert --terrain-water`, `Edits.TerrainWater`): water brushes become `TerrainWater` parts and the
  user's `terrainwater.lua` goes into the model as the normal Script `TerrainWaterScript` (embedded copy: `src/Studshift.Core/Roblox/terrainwater.lua`,
  unchanged). finish.lua then leaves the flat water meshes out. Blocks are cut to 512 studs; corner wedges are boxed, because the script errors on them.
  Not tried in Roblox: does it run in StrafesNET, does thin water show (terrain cells are 4 studs), and how WaterTransparency 1 in the script looks.
  Preview keeps the flat surface. Only surf_me, surf_garden, surf_nova and surf_techslop have water.
- **Endless drag:** right and middle drag lock the pointer and draw one that goes round the edges, since a page cannot move the real one.
  On release the real pointer is back where the drag began.
- **Fixed:** with the scenery unticked, Upload could stop with "Option --no-scenery needs a value".
- **Spawn names, asked by the user, not changed:** `Teleport0` is not enough. In StrafesNET's open source (`strafe-project`, physics.rs `checkpoint_check`),
  Teleport# and Trigger# behave the same, and to a lower number both send the player to the spawn they are on now. `ForceTeleport0` would equal `ForceTrigger0`.
  The credits exit is `ForceTrigger3` because the map says so: the way into the credits (Trigger6) is in stage 3, and the exit's target is `tele3`.
- **LightingChanger.rbxm** (from the user, in the root, not built in yet): a Script by RedAce. Parts in an `Areas` folder; when the camera is in one,
  a table of Lighting values with the part's name is applied and the effects in the folder of that name move into Lighting; `Default` otherwise.
  It checks every Heartbeat. Our `SkyRooms` script already does nearly the same for sealed rooms. Next: offer it for areas the user draws.
- **Next:** the user's play tests (surf_me first), then sky walls over open stages.

### Screenshot list, 2026-12-26 (seen in the app preview only, not in Studio or StrafesNET)
The three `Screenshot 2026-12-26 *.png` files in the root are the user's (aircontrol in Roblox, aircontrol in CS:S, surf_me in CS:S).
- **surf_me's ground cutting through stages: fixed.** CS:S draws the 3D skybox behind the whole map; ours is really there, so
  `Bsp.OutsideMap` cuts scenery away wherever it lies in open space of the map. Checked at stage 1 and the bonus 4 area.
  Known gap: where such a stage has a sky floor, the sky shows there instead of the ground.
- **Ropes and chains: added** (`RibbonExport.Ropes`), as two crossed strips in the visual meshes, so they need an upload. Still, no wind.
  Slack, width and picture scale follow Source SDK 2013 (`c_rope.cpp`: length + slack - 100).
- **Insects' particle: added.** `.pcf` files are read (`Pcf`, `ParticleFiles`): up to 8 emitters, one colour each, Roblox's own pictures, bursts left out.
  It is a green glow at (18, 624, 442) studs, near bonus 3. CS:S's own particle list leaves its file out, so CS:S may not show it either.
  Dust motes are now full bright. Garden's `inferno_fountain_master` is in no file on this PC, so it is a guessed water fountain.
- **Light beams (point_spotlight): added** the same way (`RibbonExport.Spotlights`, `sprites/glow_test02`, colour through `BspFace.Paint`).
- **Blocky light:** aircontrol has one light sample per 128 units (8 studs), so it is blocky in CS:S too (user agrees). Light cells are now
  split along the shadow edge (`BakedLight.AlongShadow`), which makes slanted edges less stair-like at no cost in triangles.
- **surf_nuclear** (gamebanana mod 388912, copy in `.research/nuclear`, for testing only) converts: smooth light, 4,285 props, 451k triangles.
  Its page licence is CC BY-NC-ND and says to ask before modifying or redistributing, so ask its author (Spy Complex) before uploading a port.
- Maps rebuild once (materials-v22).
- `.research/drive.py` builds maps in a test app and `.research/shots.mjs` takes preview pictures with headless Edge; `browser_tab` failed while the user was away.

### Notepad list (latest work; nothing here is tried in Studio or StrafesNET yet)
- **Was waiting for screenshots, now done (above):** blocky sun rays through windows on aircontrol; surf_me's
  scenery showing inside stages; insects' chains (110 `move_rope`, 12 `keyframe_rope`, not read at all); a missing
  particle effect on insects (its one `info_particle_system`).
- **Bumpy ramps:** ramps with slanted ends were cut diagonally along their whole length, and the slabs of neighbouring
  faces lay level with the ramp at its edges. Now one block plus a wedge per slanted end (`PartDecomposer.AddFace`), and
  other slabs stop short. Joins on surf faces: aircontrol 1513 to 625, surf_me 8486 to 5103. Some joins remain.
- **Scenery switch:** `Edits.Scenery`, `upload --no-scenery`. Scenery meshes are bundled in files of their own.
- **Replace a picture:** Textures tab; `<map>/replacements` and `<map>/originals`. `--replace` takes several folders split by `|`.
- **Scales:** 1/16 (default), 1/14.25, 1/13.63 (1/13.6286), 1/12. The app keeps the scale a map was built with.
  1/16 stays the default: a 2016 guide by StrafesNET's author gives surf gravity 50, and CS:S's 800 / 16 is 50.
- **CS:GO maps** (BSP 21): surf_ameliorate converts. CS:GO is not installed, so 5 materials, the sky and 8 of 14 props are
  missing. An old CS:GO install is found by itself, or put materials/, models/ or a *_dir.vpk in `Studshift Maps/assets`.
- **Beams and lasers** are neon parts (`BeamExport`). Coverage now lists every entity class nothing reads.
- **Sky rooms** can have their own lighting: put a Sky, Atmosphere etc. in `SkyRooms/Room1`. None of the maps here changes its
  sky by itself. The user offered an .rbxm of the community Lighting Changer; its store page could not be read.
- Not supported, by use in the user's maps: sounds (35), func_fish_pool (14, garden),
  func_rotating (7), doors (4), buttons (4).

### Zone and spawn names (user has not tried it)
- User rule: the lobby is always `Spawn0`, the first stage always `Spawn1`. Stage N is `SpawnN`; other places, then
  bonuses in order, take the next free numbers.
- A destination belongs to the start zone it sits inside; its own name is the fallback. Bonus zones keep their number
  (`NameCourses` used to renumber them 5 to 8 on surf_me).
- `ForceTrigger#` is used for the lobby and for teleports near a higher spawn, because `Trigger#` never goes back.
- A zone of several brushes is one box when they fill or ring it (finishes never: see the 2026-12-27 fixes above). A teleport to a missing destination is left unnamed.
- Preview: labelled spawns, lines from teleports, links both ways in the part panel (`app.html`, `fillLinks`).
- surf_me has not been uploaded. Not play tested: ForceTrigger names, Spawn0, the joined zone boxes.

### Open problem: textures missing after switching Studio accounts
The Studio script calls `InsertService:LoadAsset` on the uploaded models, which only works when Studio is
signed in as their owner. The upload key belongs to user `9624289725`; the user's other account is
`4819521904` and gets "Requester does not have permission for Asset". Open Use (459 assets done) does not
change this. The script worked on the key's account (2,391 mesh parts, 0 missing) but the place was not saved.
- Next step (user): run it on `9624289725`, File > Save to File, then open that file on the other account.
- Alternative: a new key on `4819521904`, then clear only the `Model:` entries of
  `Documents\Studshift Maps\cache\uploads.json` (keep a backup; ask first) and upload again.
- Worth building: say this on the Upload and Studio tab and in the script's error.

### Done 2026-12-23
- **Picture check:** `upload` holds back pictures with a QR code or a readable link (Windows OCR;
  CLI `--allow <text>` overrides). In the app, flagged or badly named pictures start unticked and ticking one
  uploads it. Names also match `badwords` (better_profanity, MIT). It can miss, so still look at pictures.
- **CS:S lighting** (optional; app checkbox or `visuals --baked-light`): lightmaps and prop `.vhv` lighting
  become vertex colours; finish.lua makes Lighting flat white and turns lamps off. Colours are lifted
  (`BakedLight.Lift`, by eye). "Shadows" slider (`--shadows`). The preview draws the baked colours.
  The user saw it on surf_nova in Studio and called it decent. Not tried in Studio on other maps.
  Without the option, brush meshes are tinted by their average lightmap colour.
- **Water:** see-through SmoothPlastic instead of Neon. The user has not commented on the final look.
- Rebuild in the app now rewrites finish.lua (`upload --script-only`); before, only Upload did.
- Fixed, not confirmed by the user: black light dots in the preview; WASD ignored while a text box had focus.
- Upload and Studio tab explains what needs a rebuild or upload.

- **LightingScript** (built, not seen in Studio): finish.lua sets Lighting from
  LightingScript, then saves the final Lighting and its children back into `LightingScript` in the model. Before,
  CS:S lighting deleted it. The plugin also puts back a missing one in a finished place, and a rebuild updates the
  plugin. Maps must be rebuilt once (materials-v17). Studio may ask to allow script injection for the plugin.

- **Sky rooms** (the user confirmed it on surf_aircontrol): `Bsp.SkyRooms` finds sealed areas with sky walls from the visibility
  data (surf_aircontrol: the booster bonus and a small display case; surf_nova: none, its two candidates overlap).
  Their meshes are kept apart, and finish.lua adds a client script `SkyRooms` that hides whatever is outside the
  camera's room (LocalTransparencyModifier, only on crossing). Needs a rebuild (materials-v18), an upload of the
  models that changed (7 on surf_aircontrol, no pictures) and Open Use for them. Not covered: sky walls inside
  the main area, emitters and lights of other rooms, the app preview. StrafesNET forbids LocalScripts
  (they break its physics): use a Script with RunContext Client.

- **3D skybox** (seen only in the app preview): `Bsp.Scenery` finds the sky_camera's area; its surfaces and props are
  enlarged around the map as `sky3d_` meshes, cut to 2000 studs, with no script. surf_garden (3,500 studs wide) and
  surf_me (16,400 studs wide). Its collision parts stay small at their original place. Unknown: how Roblox copes with the size.
- **Lighting detail** slider (`--light-detail` 1 to 5) and a live preview: `/preview` runs `visuals --geometry-only` into
  the map's `preview` folder. About 4 s on surf_me, 30 s on surf_garden. The lag limits (500k, 1M triangles) are guesses.
  CS:S lighting is on by default and the app's default scale is 1/16. HDR-only maps (surf_garden) now have light.
- **surf_aircontrol booster course** is now Bonus1 (`NameHiddenBonus`, a guess): nothing in the map leads to it. The
  "bonus" pad at the start only renames the player and doubles their speed on the main course, so it leads to Spawn1.
- Next: sky walls over open stages (hide meshes by what each area can see, not only sealed rooms). Maps need a rebuild (materials-v19).

### Not confirmed
Play test of surf_nova with the new build (bonuses, boosters including angled ones, teleports, zones, frame
rate, load time), particles, sprite glows, "Color strength". See-through and tinted meshes may ignore baked
colours. Overlays and decals stay full bright. Not carried over: texture blending, animation, scrolling,
reflections, sounds.

### Cautions
**Uploading is risky.** The account was warned twice for pictures with off-site links (surf_insects QR
code; surf_nova credits banner with a Twitch link). Never retry after a refusal or switch accounts to get
round one. Cleaned copies are in `replacements/` and `Documents\Studshift Maps\replacements`, which the app
uses. `peposleep` was uploaded from the app although the user had asked to add it only by hand.

### Working with the user
Keep checks small; usage is limited. Do not tell the user to run something without checking it will have the
effect described. Start test copies with `STUDSHIFT_NO_BROWSER=1` and a `STUDSHIFT_HOME` under `.research`.
The user's own Studshift may be running: never kill it by name; rename the exe to publish beside it (old
`studshift-old-*.exe` copies have piled up in `dist/studshift`). Long shell commands get truncated, so write
large files with the file tool.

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


