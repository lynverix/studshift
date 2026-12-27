# Studshift — Project Specification

`PROMPT.md` is authoritative. This file condenses it; if they disagree, `PROMPT.md` wins.

## Purpose
Convert Counter-Strike: Source (Source 1) maps, primarily KSF-style surf maps, into Roblox
assets for the StrafesNET surf system. Only maps converted with their creator's permission.

## Non-negotiable restrictions (override everything else)
- **No gameplay mechanics.** No teleports, stages, timers, checkpoints, platform logic,
  trigger behaviour, or generated gameplay scripts (the exceptions are the lighting script, D13, the visual-only sky room script, D14, and the terrain water script the user supplied, optional and off by default). Triggers/clips become parts plus
  metadata; moving geometry is exported in its initial state; animated models in reference pose.
- Never request or use `.ROBLOSECURITY` or any session cookie. API keys are never logged or hardcoded.
- Uploading is optional and explicitly configured; local export works offline without a key.
- The asset audit never claims to guarantee moderation approval and never alters content to evade moderation.
- No Source 2 work until the Source 1 pipeline is verified.

## Priorities
1 world geometry, 2 original and generated collision, 3 surf ramp accuracy, 4 static props and
models, 5 materials and textures, 6 VTF/VMT, 7 3D skyboxes, 8 lighting and water,
9 asset audit, 10 organized exports, 11 optional Open Cloud.

## Required functionality
BSPSource decompilation with bundled runtime; VMF input; direct BSP parsing; Steam/CS:S
discovery, VPK, loose and pakfile assets with provenance; recursive VTF→PNG batch export;
VMT interpretation; Asset Safety Audit (HTML + JSON, OCR, contact sheets, exclude/replace);
multiple stage VMFs with `sections.json`; displacements, water, overlays, decals; MDL/VVD/VTX/PHY;
real-geometry 3D skyboxes; fog, cubemap references; None/Baked/Hybrid lighting (default Hybrid);
atlasing; chunked Roblox export with validation report; CLI first, optional local web UI;
self-contained Windows distribution.

## Definition of done
The core pipeline works on real CS:S maps and the output is usable in Roblox Studio.

## User requirements added 2026-12-21
- File safety: never delete or overwrite existing user files (VMFs never, others only when
  explicitly configured); dedicated intermediate/output directories; originals preserved.
- No installing software or changing the machine without asking.
- Default scale 1/16, configurable, to be validated against real map dimensions and ramps.
- Geometry strategy is open: compare Parts, WedgeParts, MeshParts, Unions before choosing; keep
  the collision output strategy swappable.
- The decompiled VMF and extracted files must be used by the pipeline; BSP stays the source for
  compiled data.
- Automated tests are mandatory before further major features.
