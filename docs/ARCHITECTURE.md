# Architecture

C# / .NET 10 LTS.

```
src/Studshift.Core   library: formats, filesystem, conversion
src/Studshift.Cli    `studshift` executable
tests/Studshift.Tests xUnit
```
Namespaces in Core: `Formats` (KeyValues, VPK, VTF, VMT, BSP, VMF), `Assets` (discovery,
layered filesystem), `Imaging` (PNG), `Tools` (external processes), `Geometry`, `Roblox`.

## Data flow
```
BSP ─► BSPSource ─► VMF + extracted pakfile ─┐
 └───► BSP reader (compiled truth) ──────────┼─► MapModel (Source units, Z-up)
VMF ─────────────────────────────────────────┘        │
game/VPK/loose/pakfile ─► AssetFileSystem ─► VMT/VTF/MDL
                                                      ▼
                                  Geometry ─► Roblox writers + reports
```
Rules:
- The intermediate representation stays in Source units and axes. Conversion to studs and
  Y-up happens once, in `Roblox`, through `CoordinateTransform`.
- Visual and collision geometry are separate outputs.
- One VTF decoder serves PNG export, previews, audit, materials and lighting.
- Unsupported or lossy input is reported, never silently dropped.
