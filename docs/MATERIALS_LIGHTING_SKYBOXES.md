# Materials, Lighting, Skyboxes

## Textures
Own managed VTF decoder shared by PNG export, previews, audit, materials and lighting. Every frame,
face and depth slice can be exported (`_frameNNN`, face and slice suffixes). Format, flags, size,
frame and mip counts are written to `textures.json` so PNG conversion loses nothing silently.
HDR formats are clamped to 8 bits for PNG (recorded in the manifest). VTFLib is not linked;
VTFCmd is a differential-test oracle only.

## VMT
Preserve shader, `$basetexture`, `$bumpmap`/`$normalmap`, `$translucent`, `$alphatest`,
`$additive`, `$selfillum`, `$surfaceprop`, `$envmap`, `$reflectivity`, `$color`, and all other
parameters verbatim. `$ssbump` textures are not tangent-space normal maps.
Source normal maps are DirectX-style (green down); Roblox expects OpenGL-style, so green must be
inverted on export (to be confirmed visually in Studio).

## Lighting (planned)
BSP lightmaps are RGBExp32 per luxel, linear; baking must convert to sRGB and avoid doubling with
Roblox lights in Hybrid mode. Modes: None, Baked, Hybrid (default).

## 3D skybox (planned)
Locate `sky_camera` (origin, `scale`, usually 16). Collect geometry in its BSP area, then map
`world = (p − camOrigin) · scale`. Output real geometry in a `Skybox` folder. Results larger than
the 2048-stud part limit must be split.

## Water (planned)
Textured mesh surfaces, not Terrain water.

## Lighting script (implemented, not yet seen in Studio)
Format from the user's `lighting_plugin.lua`: a Script `LightingScript` in the `surf_` model.
- Sun: `light_environment` pitch/yaw converted with the inverse of `Lighting:GetSunDirection`
  (`(cos t cos p, sin t cos p, sin p)`, t = (ClockTime-6)*15 deg, p = latitude-23.5).
  Sources: devforum/community measurements and MaximumADHD's CelestialBodyDragger.
- `_light` colour -> ColorShift_Top. Brightness = Source value / 100, clamped 1..3 (heuristic).
- `_ambient` -> Ambient and OutdoorAmbient, gamma converted, at least 70.
- `env_fog_controller` (if enabled) -> FogColor/Start/End, distances scaled.
- Not exported: skybox textures (need asset IDs), point/spot lights, sun rays, bloom, tonemapping.
  Sky or effects placed under the script are moved into Lighting when it runs.
