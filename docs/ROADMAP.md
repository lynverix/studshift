# Roadmap (source of truth)

Status: Planned / In progress / Blocked / Partial / Completed. Work in order unless a dependency
says otherwise. "real" means tested against installed CS:S content.

| ID | Objective and requirements | Depends | Acceptance criteria | Tests | Status |
|---|---|---|---|---|---|
| **P1 Research** |||||
| 1.1 | Reference repos, licenses, scale, platform limits | – | Findings in TECHNICAL_RESEARCH | – | Completed |
| 1.2 | Project docs and roadmap | 1.1 | All required docs exist | – | Completed |
| **P2 Foundation** |||||
| 2.1 | Solution, Core/CLI/Tests, CLI dispatch, errors, exit codes, Ctrl+C | 1.2 | Build clean, `--help` works | unit | Partial |
| 2.2 | KeyValues parser | 2.1 | Parses real gameinfo/VMT/VMF | unit, real | Completed |
| 2.3 | File safety: dedicated output dirs, no deletes, no VMF overwrite | 2.1 | Refusals tested | unit | Completed |
| **P3 Filesystem** |||||
| 3.1 | Steam + CS:S discovery, manual override; `games` | 2.2 | Finds install across libraries | unit, real | Partial |
| 3.2 | VPK v1/v2 reader with CRC check | 2.1 | Sampled CS:S entries read with CRC ok | unit, real | Completed |
| 3.3 | Layered case-insensitive filesystem (pakfile > user > custom > loose/VPK), provenance | 3.1, 3.2 | Override order correct; missing reported | unit, real | Partial |
| **P4 VTF** |||||
| 4.1 | VTF header, resources, mips, frames, faces | 2.1 | Parses all stock VTFs or reports why | unit, real | Completed |
| 4.2 | Pixel and DXT decoding | 4.1 | Matches VTFCmd per format within tolerance | unit, differential | Completed |
| 4.3 | PNG writer and `textures export-png` (recursive, structure, collisions, progress, failures, manifest) | 4.2 | Converts a real folder tree; failures listed, non-zero exit | unit, real | Partial |
| 4.4 | HDR tone mapping, ATI1N/ATI2N, volume textures | 4.2 | HDR previews correct | differential | Planned |
| 4.5 | VTFLib/VTFCmd integration research; differential tests | 4.2 | Findings recorded; formats compared | differential | Completed |
| **P5 VMT** |||||
| 5.1 | VMT parse, patch/include, fallback blocks, typed properties | 2.2, 3.3 | Stock materials parse | unit, real | Partial |
| 5.2 | `material inspect`: parsed definition, resolved textures, missing | 5.1, 4.1 | Lists all references | real | Completed |
| **P6 Map input** |||||
| 6.1 | BSPSource fetch script (pinned hash) and runner: output capture, cancel, errors | 2.1 | Decompiles stock map; clear failure on bad input | real | Partial |
| 6.2 | BSP reader: lumps, entities, planes, brushes, sides, texinfo, models, pakfile | 2.2 | All stock maps read | unit, real | Partial |
| 6.3 | VMF reader: solids, sides, axes, entities, hidden | 2.2 | Decompiled stock maps read | unit, real | Partial |
| 6.4 | Normalized MapModel from VMF and BSP; `map inspect` | 6.2, 6.3 | Both inputs agree on geometry bounds | real | Partial |
| 6.5 | BSP faces, displacements, lightmaps, static prop lump; LZMA lumps | 6.2 | Counts match BSPSource | real | Planned |
| 6.6 | VMF input asset discovery and visgroup metadata | 6.3 | Visgroups and texture axes retained | unit | Planned |
| 6.7 | Pipeline consumes decompiled VMF and extracted files; BSP stays truth for compiled data | 6.3, 6.4 | Each input's contribution is tested | unit, real | Partial |
| **P7 Dependencies** |||||
| 7.1 | Dependency graph map → VMT → VTF/model, missing report, provenance | 3.3, 5.1, 6.4 | Full report for a stock map | real | Planned |
| **P8 Geometry** |||||
| 8.1 | Brush reconstruction, invalid brush report | 6.3 | Known solids exact; stock brushes valid | unit, real | Partial |
| 8.2 | Triangulation, welding, normals, UVs from texture axes | 8.1 | UVs match Hammer for fixtures | unit | Planned |
| 8.3 | Displacements | 8.2, 6.5 | Vertices match BSP disp verts | unit, real | Partial (visuals and collision; blending in 4, 8 or 16 steps, not seen in Roblox) |
| **P9 Collision** |||||
| 9.1 | Exact part decomposition (box/wedge/shell), deviation metric | 8.1 | Box and ramp fixtures deviate < 0.001 stud; shell protrusion measured | unit | Partial |
| 9.2 | Classification (solid, clip, trigger, water, nodraw) | 9.1 | Correct folders | unit, real | Partial |
| 9.0 | Geometry strategy research: Parts, WedgeParts, MeshParts, Unions; Studio test export | 9.1 | Measured comparison; user Studio results | Studio | Completed (Parts; no bumps in play test) |
| 9.3 | `.rbxmx` writer and `convert` (collision, Attributes, no scripts) | 9.1, 9.2 | Opens in Studio; ramps match | unit, Studio | Completed (user played surf_nova) |
| 9.7 | Per-map scale, several scales per run, default 1/16 | 9.3 | One model and report per scale | real | Completed |
| 9.6 | Opt-in StrafesNET names (Surf, Trigger#, Spawn#) with editable spawns.json; no scripts | 9.3 | Names correct on a permitted surf map | unit, real | Completed (user: bonuses work); stage, lobby and bonus numbering reworked, awaiting user check |
| 9.4 | Precise/Balanced/Optimized modes, safe merging | 9.3 | Fewer parts, no surface change in Precise | unit | Partial (no modes; hidden faces, cylinders and merging; surf_me 42,745 to 24,942 parts) |
| 9.5 | Displacement and model collision | 8.3, 11.4 | Within measured tolerance | real | Partial (displacement and prop .phy collision; user confirmed terrain on surf_nova; terrain simplified within 0.25 studs and buried triangles dropped, not played; tolerance against CS:S not measured) |
| **P10 Visual export** |||||
| 10.1 | glTF chunk writer, material grouping, 20k-triangle split | 8.2, 4.3, 5.1 | Imports in Studio aligned with collision | unit, Studio | Partial (textured maps confirmed by the user in game) |
| **P11 Models** |||||
| 11.1 | MDL/VVD/VTX meshes, reference pose | 3.3 | Stock props valid | real | Partial (highest detail, first body choice; matches .phy bounds on surf_nova) |
| 11.2 | Static/dynamic prop placement | 11.1, 6.5 | Matches BSP | real | Partial (static and dynamic props placed; alignment not checked prop by prop) |
| 11.3 | Prop materials/skins | 11.2 | Correct textures | real | Partial (materials and skins; not checked prop by prop) |
| 11.4 | PHY parsing and generated fallback | 11.1 | Hulls match visual extents | real | Partial (static/dynamic prop .phy collision; no generated fallback) |
| **P12 Sections** |||||
| 12.1 | Multi-VMF comparison, visgroup/hidden serialization study | 6.6 | Ambiguities reported; verified with user snapshots | unit, real | Planned |
| 12.2 | `sections.json`, spatial chunking fallback | 9.3 | Edits honoured on re-export | unit | Planned |
| **P13 Visual effects** |||||
| 13.1 | Overlays and decals | 10.1 | Placement correct | real | Partial (flat overlay quads and decals; not verified in Studio) |
| 13.2 | Water meshes, or Roblox terrain water | 10.1 | Textured, normal mapped | Studio | Partial (flat coloured surface; optional terrain water by script, not seen in Roblox) |
| 13.3 | 3D skybox | 10.1, 11.2 | Real geometry aligned | Studio | Partial (surf_garden and surf_me in the app preview, cut away inside the map; not seen in Studio) |
| 13.4 | Fog, cubemap references, sun/ambient | 9.3 | Applied by the lighting script only (D13) | unit | Partial (sun, ambient, fog, local lights; no cubemaps) |
| 13.5 | 2D skybox | 10.1 | Six faces, no visible seams | unit, Studio | Partial (exported for four maps; not verified face by face) |
| 13.6 | Particles, dust, rain, sprites as Roblox emitters | 6.5 | Each effect entity reproduced or reported | unit, Studio | Partial (emitters, sprite glows and preview built; not seen in Studio) |
| 13.7 | Glow ($selfillum) and additive materials | 10.1 | Visual comparison | Studio | Partial (glow built, additive faked; not seen in Studio) |
| **P14 Lighting/atlas** |||||
| 14.1 | None/Baked/Hybrid baking | 6.5, 10.1 | Visual comparison | Studio | Planned |
| 14.2 | Atlas packing, UV remap, padding, budgets, memory report | 10.1 | No bleeding; budget enforced | unit | Planned |
| **P15 Audit** |||||
| 15.1 | Inventory, PNG dump, contact sheets, name rules, HTML/JSON | 4.3, 7.1 | Reports for stock map | unit, real | Planned |
| 15.2 | Local OCR and visual classification research and integration | 15.1 | Licensed, offline | fixtures | Planned |
| 15.3 | Exclude/replace, model previews | 15.1 | Honoured by export | unit | Planned |
| **P16 Delivery** |||||
| 16.1 | `validate` command and report | 9.3, 10.1 | Oversize/missing/budget flagged | unit | Planned |
| 16.2 | Open Cloud upload with asset-ID cache | 10.1, user key | Uploads verified | mock, live | Partial (uploads and Open Use verified live on four maps); QR and link check before upload added, not yet used on a real upload |
| 16.6 | Local preview without uploading: opt-in deploy of textures and meshes into Studio's content folder (rbxasset://), in the CLI and exe | 10.1 | Feasibility verified in current Studio; textured map visible; existing files untouched | Studio | Planned |
| 16.3 | Optional local web UI | stable CLI | Served by the exe | manual | Partial (browser page: pick, build, check pictures, upload, Open Use; upload and Open Use not yet run from it) |
| 16.4 | Self-contained win-x64 publish with BSPSource and licenses | 6.1 | Runs on a clean machine | manual | Partial (scripts/publish.ps1; not tried on a clean machine; BSPSource license file not bundled) |
| 16.5 | Real surf map validation, performance and memory measurement | core, user maps | Playable in StrafesNET test | real | Partial (four maps built; user completed surf_insects; performance not measured) |
| 16.7 | Report of everything skipped or approximated (entities, materials, props, files) | 10.1 | No silent omissions | unit, real | Partial (entities, warnings, missing files, material settings) |
