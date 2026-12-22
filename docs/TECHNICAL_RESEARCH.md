# Technical Research

Checked 2026-12-21. Reference clones live in `.research/` (git-ignored).

## Source2Roblox (commit 2dd2f6e, 2024-01-31)
- .NET Framework 4.7.2, ~10k lines. Marked unmaintained by its author.
- **No license file; GitHub reports `license: null`.** All rights reserved by default, so
  Studshift copies no code from it. Only format facts and math conventions are referenced.
- Scale: `Program.STUDS_TO_VMF = 12` (Program.cs:20); positions are divided by it.
  It was 16 in c64b4f9 (2021-08-30) and became 12 in b470088 (2021-09-01), the commit that added
  `Util/AssetManager.cs`. AssetManager was removed in ab42fb7 (2024-01-31).
- Axis mapping: `(x, y, z) → (x, z, −y)` (a proper rotation, no mirroring). Entity angles are
  composed with a ±90° yaw offset.
- Reads BSP directly (not VMF); windings are built by clipping a large quad per plane.
  `RemoveDuplicates` loops `j = Count + 1`, so it never runs.
- The removed AssetManager read Studio session cookies from the registry to upload. Forbidden here.
- No adequate original or generated collision.

## StrafesNET (git.itzana.me/StrafesNET/strafe-project)
- `lib/bsp_loader` (MIT OR Apache-2.0): `VALVE_SCALE = 1/16`, same axis mapping.
- `lib/common` player physics uses gravity `800 * 1/16` = 50 studs/s², hull 33×73×33 units.
- `lib/rbx_loader` handles Part, WedgePart, CornerWedgePart, MeshPart, UnionOperation.
- Unverified: which collision shapes the **live Roblox game** honours (see STATUS open questions).

## BSPSource (v1.4.8, 2026-04-09)
- Unlicense (public domain). Libraries: Apache-2.0 and BSD (MigLayout).
- `bspsrc-windows.zip` (45.8 MB, sha256 6297f7fa567adbaf72738b0a707ff45916edc920c66543098408e4b9d41ec4a9)
  ships a jlink runtime: Eclipse Adoptium 24.0.2, GPLv2 + Classpath Exception (`legal/`).
  Redistribution is allowed if the license files travel with it. No Java install is needed.
- Headless CLI: `bin\java.exe -m info.ata4.bspsrc.app/info.ata4.bspsrc.app.src.BspSourceLauncher
  [--unpack_embedded] -o out.vmf in.bsp`. Verified: stock `de_dust2.bsp`, exit 0, ~1 s.
- Documented losses: func_instance*, func_viscluster, info_no_dynamic_shadow. Also inherent to BSP:
  VisGroups, hidden state and original brush/face splitting are not recoverable.

## VTFEdit Reloaded (2.1.10, 2026-02-18)
- VTFLib: LGPL-2.1. VTFCmd and VTFEdit: GPL. Release zip bundles DevIL.dll (LGPL).
- Release zip sha256 9b221a3f3e00502275f5eda79305ec4bcb0032dc7905620cd02d4f74992ba4d7.
- VTFCmd options include `-folder -output -recurse -exportformat`; `-help` verified locally.
- Studshift decodes VTF itself and uses VTFCmd only as a test oracle (see DECISIONS).

## Roblox platform constraints
- Part size 0.001–2048 studs; below 0.05 is simulated as 0.05.
- Mesh budget: 20,000 triangles per mesh. Textures up to 4096² per texture spec (PBR guidance 1024²).
- A `.rbxlx` MeshPart refers to mesh *asset IDs*; geometry cannot be embedded in the file.
  Local mesh output therefore needs the Studio 3D Importer (.fbx/.gltf/.obj) or an upload.
- Open Cloud Assets API: ≤20 MB per call; Image/Decal (png/jpeg/bmp/tga, <8000²), Model
  (fbx/gltf/glb/rbxm/rbxmx). Raw Mesh upload only accepts data downloaded from Roblox.
  Decal upload yields a separate image ID; upload as `Image` for texture properties.
- `AssetService:CreatePlatformContentAsync` (announced out of beta 2026-12-16) lets Studio
  plugins publish EditableMesh/EditableImage content; a candidate for an assembly plugin.

## Local environment
CS:S at `C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Source` (20 stock maps,
no surf maps). Roblox Studio installed. .NET 10 SDK 10.0.405 installed per-user at
`%LOCALAPPDATA%\Microsoft\dotnet`. No system Java.

## Not yet researched
PHY internals, Roblox moderation policy text, OCR engine choice, rbxm binary format.

## VTFLib / VTFCmd integration (researched 2026-12-21 with VTFCmd 2.1.10)
- `-file`/`-folder "dir\*.vtf" -recurse -output -exportformat png` works with **backslash** paths.
- With forward-slash paths it wrote nothing in our tests.
- Exit code is 0 even when files fail.
- `-recurse` flattens the tree: same-named files in different folders collide ("Error creating
  png file"), so folder structure is lost.
- Animated and cubemap textures export one image only (first frame/face).
- VTFLib reads ARGB8888 with channel positions R=3, G=0, B=1, A=2.
- Options: P/Invoke VTFLib (LGPL; native DLL to ship), run VTFCmd (GPL; limits above), own decoder.
  Choice: own decoder, VTFCmd as test oracle. A VTFCmd backend is not offered at runtime.
- Unverified: which ARGB8888 order the game engine uses; frames/faces beyond the first cannot be
  compared with VTFCmd and are covered by synthetic layout tests only.
