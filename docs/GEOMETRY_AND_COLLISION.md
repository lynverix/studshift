# Geometry and Collision

## Coordinates
Source: Hammer units, Z-up. Roblox: studs, Y-up. `(x, y, z) → (x·s, z·s, −y·s)` (determinant +1).
Default `s` = 1/16, configurable (`source2roblox` = 1/12). Still to be validated on real ramps.

## Brushes
Each side is a plane. VMF gives three points; outward normal = `normalize((p2−p0) × (p1−p0))`.
On de_dust2, 2157 of 2254 VMF brushes built have the same rounded bounds as a BSP brush; the
rest have not been investigated. Faces are a large quad clipped by every other plane.

## Collision sources (current)
- BSP input: brush lumps with contents flags; brush entities via their submodel trees.
- VMF input: solids, classified by tool materials and entity class.
- Not handled: displacements, static props, `LUMP_PHYSCOLLIDE`, 3D skybox separation.

## Target physics (from the user, 2026-12-21)
The StrafesNET surf and bhop games use custom physics. Roblox collision fidelity cannot make
MeshParts accurate for it, so MeshParts have CanCollide = false and collision is built from
separate Parts. Therefore: visuals = MeshParts (no collision); collision = primitive parts.
Roblox's own physics (rolling balls, CollisionFidelity) is not a measure of in-game behaviour.

## Output strategy: Parts chosen; decomposition details NOT SETTLED
Unions are ruled out for collision (user, 2026-12-21). The user does not plan a map test;
remaining questions are answered directly by the user.
`CollisionExporter.Export` takes the strategy as a parameter. Current default:
box → Part; right prism → WedgePart(s); mitred right-triangle prism → WedgeParts plus CornerWedges
(one cut direction only); other convex brush → 0.01-stud shell, inset so nothing protrudes. A ramp face
with slanted ends is one block plus a wedge at each end, and slabs beside a ramp or floor stop short of it.

| Option | Accuracy for convex brushes | Instances, de_dust2 | Uploads | Can Studshift write it offline | StrafesNET Rust loader |
|---|---|---|---|---|---|
| Part/WedgePart solid + shell | Faces exact by construction (not verified in Studio); shell is hollow and can protrude ≤0.05 stud | 13,732 parts from 2150 brushes; 2286 have a side <0.05 | none | yes | collides |
| MeshPart per brush | Documented as never 1:1 even with Precise; a single convex brush with `Hull` should match, untested | about 2150 | up to one per unique brush | no (needs asset IDs) | **physics disabled** |
| Union per brush | Unknown; engine decomposes | about 2150 | creates union assets/data | no (needs Studio CSG; PhysicsData format undocumented) | loads union physics |

Sources: Creator Hub `parts/meshes`, `CollisionFidelity` enum, `parts/solid-modeling` (inputs
must be closed manifolds); `strafe-project/lib/rbx_loader/src/mesh.rs` ("disable physics", empty
physics groups), commit 7618056.

Part sizes: 0.001–2048 studs, simulated at ≥0.05. No documented maximum instance count was found.
The live StrafesNET Roblox game's behaviour is unknown.

Still open: whether WedgeParts, thin slabs and seams behave correctly in the game (STUDIO_TESTS.md
and a StrafesNET map test). The MeshPart and Union rows are kept for reference.
Possible improvements: merge coplanar slabs, solid decomposition for mitred ramps, fewer slivers.

## Accuracy measurement
Tests sample points to show box/prism decompositions fill exactly the source volume, and check the
shell covers face centres and stays within 0.1 stud. Real maps only report outward protrusion.

## User answers, 2026-12-21
- WedgeParts and CornerWedgeParts surf; curves are built from them (Archimedes).
- Minimum part thickness is about 0.01 or smaller (user's estimate).
- Any overlap or bump between ramps, e.g. along a shared spine, stops the player. **The current
  shell decomposition violates this**: its slabs overlap at edges and protrude up to 0.0496 stud.
- No part limit; practical limits are upload size and the player's PC.
- Unverified in our exports: the user-reported behaviour has not been tested with Studshift output.

StrafesNET loader (commit 7618056): a slope is walkable when unit normal Y > 0.75 (surfed when
steeper than about 41.4°); contact names include `Surf` and `Platform`.

A user measurement from a VMF Importer copy of de_dust2 (16.8 × 8.8 × 21.6 studs) matched no
single brush. Those values are whole Hammer units at 1/20 (336 × 176 × 432), not at 1/16, so that
import probably used another scale. It does not validate 1/16.

Second measurement from the same copy: a crate of 12.8 studs cubed. Stock de_dust2 has 64, 96 and
128 unit crates; 128 units gives exactly 0.1 studs/unit (1/10), so that import likely used 1/10.
This is inferred, as the crate was not matched by position. The default stays 1/16 (user decision).

## Prop collision
Solid (`solid 6`) props use their `.phy`: IVP compact surfaces of convex ledges, metres with axes
(x, -z, y) relative to Source, placed by origin, QAngle and uniformscale, then decomposed like
brushes. Verified on synthetic data and by surf_nova loading; placement not yet confirmed in game.
