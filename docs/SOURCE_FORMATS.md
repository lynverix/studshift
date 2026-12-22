# Source 1 Formats

Implementation state per format is tracked in ROADMAP.md.

| Format | Role | Handling |
|---|---|---|
| KeyValues | VMT, VMF, gameinfo, libraryfolders | Own tokenizer/tree; `//` comments, quoted/bare tokens, `[$cond]` tags, duplicate keys kept, no escape processing |
| VPK v1/v2 | game archives | `_dir.vpk` tree; entry = preload bytes + archive slice (index 0x7FFF = inside the dir file); CRC32 verified |
| VTF 7.0–7.5 | textures | Header; 7.3+ resource directory; mips stored smallest to largest, then frame, face, slice |
| VMT | materials | Shader = root key; `patch` shader with `include`/`insert`/`replace`; dx-level fallback blocks |
| BSP v19–21 | compiled map | `VBSP`, 64 lumps, per-lump LZMA (supported); lump 40 = pakfile zip, entries may be LZMA (method 14, supported) |
| VMF | editable map | world, solid, side (3 plane points, uaxis, vaxis), dispinfo, entity, visgroups, hidden |
| MDL/VVD/VTX/PHY | models | MDL structure, VVD vertices and fixups, VTX strips per LOD, PHY IVP collision (not yet implemented) |

A map's pakfile overrides game content; `custom/` content overrides VPKs.
