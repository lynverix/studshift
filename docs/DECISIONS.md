# Decisions

| # | Decision | Alternatives | Reason |
|---|---|---|---|
| D1 | C# / .NET 10 LTS | Rust (matches StrafesNET libs) | Preferred by spec; self-contained publish |
| D2 | No Source2Roblox code reuse | Port it | It has no license |
| D3 | Default scale 1/16, configurable; `source2roblox` preset 1/12 | 1/12 default | StrafesNET's Source loader (bsp_loader) uses 1/16; the live Roblox game was not inspected. **Confirmed by user 2026-12-21**; still to be validated on real ramps |
| D4 | Own managed VTF decoder | P/Invoke VTFLib; shell out to VTFCmd | No native/LGPL/GPL redistribution, full control of frames/faces; VTFCmd is the comparison oracle in tests |
| D5 | Own PNG encoder on `ZLibStream` | ImageSharp, System.Drawing | No license terms or dependency; preserves exact RGBA |
| D6 | BSPSource as a separate process using its bundled runtime | Require system Java | No manual Java setup |
| D7 | BSPSource fetched by pinned URL + SHA-256, not committed | Commit binaries | Repo size; verifiable; release packaging includes it with licenses |
| D8 | Collision as native Roblox parts; MeshParts visual only, CanCollide false (user: games use custom physics) | MeshPart collision | Exact planes, no uploads, no convex decomposition |
| D9 | Visual meshes as glTF (**provisional**, untested) | MeshParts in XML | XML cannot embed mesh data |
| D10 | BSP brushes, not the decompiled VMF, are the collision source for BSP input | VMF only | Compiled brushes are what the game collides with |
| D11 | All writes go through `OutputDirectory` (new/empty/own directory, no deletes, no VMF overwrite) | Per-command checks | User file-safety rules |
| D12 | BSPSource always decompiles into a new empty directory | Delete and rewrite | Same |
| D13 | Generate `LightingScript` (Lighting properties, parents its own children); `--no-lighting` omits it | No scripts at all | User-requested StrafesNET lighting format; it is not gameplay, which is what PROMPT.md forbids |
| D14 | Client script `SkyRooms`, only on maps with sealed sky rooms: hides what is outside the camera's room | Sky picture on the walls (no depth); moving the sky per frame | User-requested; Roblox has no surface that shows the sky and hides what is behind it. Visual only |
