# Studshift — Autonomous CS:S to Roblox Map Converter

You are responsible for researching, designing, implementing, testing, and maintaining a complete Counter-Strike: Source to Roblox map conversion application.

Your objective is to build a reliable, production-quality tool capable of converting complete CS:S maps into Roblox-compatible geometry, models, textures, materials, lighting, collision, and environmental assets.

You have access to Devin IDE, your available development tools, and a Devin Pro plan. Use the available development capabilities effectively for repository research, implementation, testing, debugging, and project management.

This is an autonomous development project. You are responsible for creating the roadmap, deciding the implementation order, and progressing through the work without requiring me to provide a separate prompt for every phase.

Do not merely create a plan and stop. Research the project, establish its documentation, create the roadmap, and immediately begin implementation.

---

# 1. PROJECT PURPOSE

Build a modern Counter-Strike: Source to Roblox map converter.

The primary use case is porting surf maps, particularly KSF-style maps, into Roblox for StrafesNET.

Maps will only be converted with permission from their respective creators.

The application should reproduce maps as accurately as reasonably possible, both visually and physically.

Use the following projects as major technical references:

**Source2Roblox**

https://github.com/MaximumADHD/Source2Roblox

**BSPSource**

https://github.com/ata4/bspsrc

**VTFEdit Reloaded**

GitHub: https://github.com/Sky-rym/VTFEdit-Reloaded

GameBanana: https://gamebanana.com/tools/10059

Source2Roblox is a major reference for geometry reconstruction, texture processing, model processing, and Roblox export.

BSPSource is a major reference and dependency for decompiling compiled Source 1 BSP files into editable VMF files.

VTFEdit Reloaded is a major reference and potential dependency for Valve texture and material processing.

Do not blindly copy any of these projects' architectures. Investigate their implementations, limitations, dependencies, and licenses. Reuse code only where its licensing permits.

The initial target is Counter-Strike: Source and Source 1 formats. Do not attempt Source 2 support until the Source 1 implementation is functional and verified.

---

# 2. ABSOLUTE FUNCTIONAL RESTRICTION: NO GAMEPLAY MECHANICS

This application must ONLY reproduce maps visually and physically.

It must NOT recreate map gameplay mechanics.

Do not implement:

- Teleport systems.
- Stage progression.
- Timers.
- Checkpoints.
- Moving platform logic.
- Trigger scripts.
- Map-specific gameplay mechanics.
- Any other gameplay behavior.

The objective is to create map assets that can be used by the existing StrafesNET Roblox surf system.

Relevant geometry, entity information, and physical properties should still be preserved.

Examples:

- Trigger volumes can become actual Roblox parts.
- Clip geometry can become physical geometry.
- Nodraw geometry can be retained in separately organized folders.
- Entity properties should be preserved as Roblox Attributes or equivalent metadata.
- Moving geometry should be exported in its original initial state.
- Animated models can be exported in their reference pose.
- Surface properties and collision information should be preserved wherever possible.

Do not generate gameplay scripts.

This restriction takes priority over every other feature request or implementation decision.

---

# 3. SOURCE2ROBLOX RESEARCH AND REUSE

Thoroughly investigate the original Source2Roblox repository before designing replacement systems.

https://github.com/MaximumADHD/Source2Roblox

Inspect relevant source files and subsystems, including:

- AssetManager.
- Geometry.
- World.
- Models.
- Textures.
- FileSystem.
- Util.
- Other relevant implementation files.

Pay particular attention to:

- Brush reconstruction.
- Vertex generation.
- Polygon triangulation.
- UV generation.
- Mesh construction.
- Coordinate conversion.
- Texture processing.
- Model processing.
- Roblox export.

### Hammer-to-Roblox scaling

There is a conversion variable in the original repository, located in or associated with `AssetManager`, describing the Hammer-to-Roblox unit conversion.

Locate the actual variable, its value, and the surrounding implementation.

Do not guess its value.

Understand the original project's coordinate conventions, axis orientation, scaling, and transformation logic.

Use the original conversion as the initial reference unless research or testing demonstrates a reason to change it.

Make the global conversion scale configurable.

Preserve relative dimensions, coordinates, orientations, and transformations.

### Code reuse

Check repository and dependency licenses before copying implementation code.

Document which algorithms or code were reused, which were independently implemented, and why.

Do not introduce unnecessary dependencies from an outdated project simply because they are present in the original repository.

---

# 4. BSPSource INTEGRATION — REQUIRED

Integrate the official BSPSource project:

https://github.com/ata4/bspsrc

BSPSource should be the first processing stage for BSP inputs.

Its purpose is to decompile compiled Source 1 BSP maps into VMF files and extract embedded assets.

### BSP input pipeline

When a user supplies a BSP:

1. Preserve the original BSP.
2. Invoke BSPSource through its command-line interface.
3. Decompile the BSP into a VMF.
4. Extract embedded BSP Pakfile contents where available.
5. Store generated VMFs and extracted files in an organized intermediate directory.
6. Parse the generated VMF.
7. Parse the original BSP directly wherever additional compiled information is required.
8. Resolve referenced materials, textures, models, and other dependencies.
9. Continue through asset discovery and inspection.

### Existing VMF input

When the user supplies an existing VMF, skip BSPSource decompilation.

Still support asset discovery, material resolution, and all other processing stages.

### Important limitations

Do not treat the decompiled VMF as a perfect reconstruction of the original editable map.

Investigate BSPSource's actual decompilation limitations.

Certain entities, information, or original Hammer editing structures may not be recoverable.

Continue reading the original BSP directly for information that may be altered or lost during decompilation, especially:

- Compiled geometry.
- Collision information.
- Lighting information.
- Embedded assets.
- Other relevant compiled structures.

### Integration requirements

- Capture process output.
- Handle errors and exit codes.
- Support cancellation.
- Report decompilation progress.
- Preserve intermediate files when requested.
- Provide a clear error when decompilation fails.
- Respect BSPSource's license and distribution requirements.
- Manage its required Java runtime appropriately.

The end user should not have to manually install Java or configure BSPSource.

Investigate a suitable packaging or dependency-management approach, including redistribution permissions.

Do not assume bundling a Java runtime is permissible without checking its licensing.

---

# 5. VTFEDIT RELOADED AND VTFLIB INTEGRATION — REQUIRED

Investigate and use VTFEdit Reloaded as a major technical reference for Source texture and material processing.

**GitHub:**

https://github.com/Sky-rym/VTFEdit-Reloaded

**GameBanana:**

https://gamebanana.com/tools/10059

VTFEdit is a tool for viewing, creating, converting, and editing:

- VTF (Valve Texture Format).
- VMT (Valve Material Type).

It supports working with different Source texture formats and provides texture conversion and material editing functionality.

The project also contains VTFLib, which provides functionality for reading and writing VTF and VMT files, and VTFCmd, which provides command-line texture processing.

Investigate the actual implementations instead of assuming their functionality from descriptions alone.

## 5.1 VTFLib

Investigate VTFLib as a possible way to handle VTF and VMT operations.

Its C/C++ library interface may be useful for integrating texture functionality into the C# application.

Evaluate possible approaches:

- Native library integration.
- P/Invoke or another appropriate interop mechanism.
- A separate conversion process.
- Independent C# implementations for selected functionality.

Choose the approach that provides the best combination of reliability, compatibility, maintainability, and performance.

Check the actual license of each component before including or distributing it.

The repository distinguishes between VTFLib licensing and the licenses of its example applications. Respect those differences.

Do not assume the entire repository can be redistributed under one license.

## 5.2 VTFCmd

Investigate VTFCmd as a command-line utility for automated texture processing.

Repository documentation includes functionality such as:

- File-based processing.
- Folder-based processing.
- Recursive directory processing.
- Output directory selection.
- Texture format selection.
- VTF export format selection.
- Alpha handling.
- Mipmap controls.
- Other texture generation settings.

The documented folder conversion interface includes options similar to:

`-folder`
`-output`
`-recurse`
`-exportformat`

Test the actual executable and available options.

Determine whether its VTF-to-PNG conversion works correctly and whether it can be integrated reliably into the Studshift pipeline.

Do not assume every documented option works in every distributed build.

## 5.3 VTF functionality

The application must support:

- Opening and decoding VTF files.
- Reading texture dimensions.
- Reading relevant format and flag information.
- Handling alpha channels.
- Handling normal maps.
- Handling mipmaps.
- Handling animated textures and frames.
- Handling cubemap faces where applicable.
- Converting VTF textures into PNG.
- Exporting other useful image formats where appropriate.
- Inspecting texture previews.
- Preserving relevant texture metadata.

Do not silently discard texture information without documenting what was lost.

## 5.4 VMT functionality

VMT is a material definition format, not an image format.

Implement parsing and interpretation of VMT files.

Preserve relevant information such as:

- Shader names.
- Base texture references.
- Normal map references.
- Transparency settings.
- Surface properties.
- Reflectivity.
- Material flags.
- Relevant shader parameters.
- Emissive parameters.
- Other supported material properties.

Support useful diagnostic output showing the parsed material definition and its resolved textures.

Investigate VTFEdit's VMT editing and creation functionality as a reference for material manipulation.

The converter must not treat VMT files as ordinary images or attempt to export them as PNG.

## 5.5 Built-in batch VTF-to-PNG conversion

This is an explicit application requirement.

I want a feature that can take an entire folder of Source textures and convert its VTF files into PNG images.

The feature must be accessible from Studshift itself.

The user should not need to manually open VTFEdit and convert each file.

Support:

- Selecting an input directory.
- Selecting an output directory.
- Recursive directory scanning.
- Converting all discovered VTF files.
- Preserving the relative directory structure where practical.
- Maintaining recognizable filenames.
- Handling filename collisions safely.
- Reporting failed conversions.
- Showing conversion progress.
- Handling animated textures and multiple faces appropriately.
- Avoiding unnecessary duplication.
- Optional PNG compression or output settings where appropriate.

Provide a command-line interface similar to:

`studshift textures export-png --input "path" --output "path" --recursive`

The exact command syntax can be adjusted to the final CLI design.

Also provide this functionality to the Asset Safety Audit so that original source textures can be inspected as ordinary image files.

The conversion pipeline must be tested against actual CS:S VTF files, including textures with transparency, normal maps, animations, and other nontrivial formats.

Do not assume that all VTF textures are simple static RGB images.

## 5.6 VTFEdit as a standalone reference

VTFEdit itself is a graphical application.

Do not assume its GUI can be embedded into Studshift or used as a suitable automated processing backend.

Prefer VTFCmd, VTFLib, or an independently implemented processing system for automated operations.

VTFEdit can remain an optional external editing tool for manual inspection or modification.

Do not require the user to install VTFEdit for Studshift's core conversion functionality.

---

# 6. SOURCE FILESYSTEM AND ASSET DISCOVERY

The application must discover the dependencies referenced by a map.

Support:

- Automatic Steam installation detection.
- Automatic CS:S installation detection.
- Manual game-directory selection.
- Custom asset directories.
- VPK archives.
- Loose game files.
- BSPSource-extracted assets.
- Custom map dependencies.

Resolve materials, textures, models, and other referenced assets automatically.

Implement:

- VPK directory and archive relationships.
- Asset lookup.
- Case-insensitive path resolution.
- Loose-file overrides.
- Caching.
- Duplicate resolution.
- Missing dependency reporting.

Do not load every installed game asset into memory unnecessarily.

Track the provenance of each asset so its original source can be identified.

---

# 7. ASSET SAFETY AUDIT

Implement an optional feature called **Asset Safety Audit**.

This is important because the application may eventually export assets to Roblox, where prohibited imagery, text, or other content could lead to moderation.

The audit should happen after asset discovery and before final Roblox export or upload.

Its purpose is to identify potentially problematic assets so the user can review, exclude, or replace them before uploading.

It must NOT claim to guarantee Roblox moderation approval.

## 7.1 Texture inspection

Support:

- VTF texture decoding.
- PNG conversion.
- Temporary PNG generation.
- Optional permanent PNG export.
- Texture previews.
- Contact sheets.
- OCR for visible text.
- Visual content inspection.
- Detection of potentially problematic imagery.

The user should have an option to export source textures as PNG files for inspection.

For example:

`--export-source-images png`

This should export discovered source images into a dedicated directory while retaining their original asset paths and recognizable filenames.

Reuse the VTF processing infrastructure described in the VTFEdit integration section rather than creating an unrelated texture conversion implementation.

Inspect relevant textures, decals, overlays, and other image-based assets.

## 7.2 Model and material inspection

Inspect:

- MDL filenames.
- Model paths.
- Model names.
- VMT filenames.
- Material names.
- Texture references.
- Relevant entity names.
- Relevant entity properties.

Where practical, generate model previews for manual inspection.

A filename alone must not be treated as proof of a policy violation.

## 7.3 Inspection technology

Research suitable methods for local asset inspection.

Prioritize approaches that do not require sending original textures or models to unrelated third-party services.

Possible approaches include:

- Filename and metadata checks.
- Rule-based checks.
- OCR.
- Local visual content classification.
- Human review through generated previews.

An optional external inspection service may be considered separately, but it must never receive user assets without explicit configuration and authorization.

Do not require paid AI APIs for the core converter.

## 7.4 Audit reports

Generate:

`asset-audit.html`

A browsable report containing thumbnails, filenames, source paths, warnings, and inspection results.

Also generate:

`asset-audit.json`

A machine-readable report containing the full inspection results.

Use transparent categories such as:

- No obvious issues detected.
- Manual review recommended.
- Potential policy concern.
- Inspection failed or inconclusive.

Include reasons and confidence information where available.

## 7.5 User controls

Allow the user to:

- Review flagged assets.
- Exclude individual assets from export.
- Replace assets with authorized alternatives.
- Export source textures to PNG.
- View model names and paths.
- Re-run the audit.
- Save the audit report.
- Continue conversion without uploading flagged assets.

Provide CLI options similar to:

`--asset-audit`
`--export-source-images png`
`--audit-model-names`
`--audit-textures`
`--audit-report`

Adapt the actual command structure to the application.

Do not automatically disguise, rename, recolor, crop, or modify prohibited content to evade moderation.

The purpose is to help prevent problematic uploads, not circumvent Roblox moderation.

## 7.6 Permissions and provenance

Permission from a map creator does not automatically establish redistribution rights for every third-party or base-game asset used by that map.

Track asset sources and allow assets requiring separate permission to be excluded.

Distinguish between potential content-policy concerns and copyright or licensing concerns.

Use current official Roblox policies as references and document when policy information was last checked.

The application must clearly state that an audit cannot guarantee approval.

---

# 8. VMF AND STAGE ORGANIZATION

My Hammer workflow involves creating multiple VMF snapshots.

I make only one stage or bonus visible, save the map as a separate VMF using Save As, and repeat the process for other stages.

I want to supply these VMF files together and have the converter organize their contents into the correct Roblox folders.

Investigate Hammer's actual VMF visibility and VisGroup serialization behavior.

Do not assume that hidden geometry has been deleted.

Do not assume every VMF snapshot contains all the original map geometry.

Use actual VMF parsing and comparisons to establish what the supplied files contain.

### Multiple VMF support

Support supplying multiple VMFs for one map.

The application should:

- Parse each VMF independently.
- Compare their contents.
- Identify common geometry.
- Identify geometry unique to individual snapshots.
- Associate geometry with its corresponding stage or bonus.
- Avoid unnecessary duplication.
- Preserve stage-specific environmental information where possible.

Use stable identifiers where available and geometric comparisons where necessary.

If stage membership cannot be determined reliably, report ambiguities instead of guessing.

### BSP-only fallback

BSP-only maps must remain supported.

Where stage VMFs are unavailable, implement automatic spatial organization.

Do not pretend spatial partitioning can reliably identify stage numbers or bonuses.

### Editable organization

Generate a section manifest such as:

`sections.json`

Allow the user to rename, reorganize, include, exclude, and configure sections without reopening Hammer.

The final Roblox output should have clearly separated folders for stages, bonuses, and other map components.

---

# 9. BSP AND VMF PARSING

Implement the parsing systems for Source 1.

Support relevant information from BSP and VMF, including:

- World geometry.
- Brush definitions.
- Brush sides.
- Displacements.
- Material references.
- Texture axes.
- Surface flags.
- Map entities.
- Entity properties.
- Static prop references.
- Overlays.
- Water surfaces.
- Lighting information.
- Skybox information.

Understand the differences between compiled BSP information and editable VMF information.

Do not make the parsing architecture dependent on BSPSource output alone.

Build a normalized intermediate representation that allows the application to process map data consistently regardless of its original input format.

---

# 10. WORLD GEOMETRY AND COLLISION

Implement an accurate world geometry reconstruction pipeline.

Support:

- Brush reconstruction.
- Brush-side plane intersections.
- Polygon reconstruction.
- Triangulation.
- Vertex deduplication.
- Normals and winding order.
- Source texture-coordinate generation.
- Displacements.
- Water geometry.
- Mesh grouping.
- Mesh generation.

Use Source2Roblox's existing implementation as a technical reference.

## 10.1 Collision system

Collision is a major priority.

The original Source2Roblox implementation does not adequately support original collision extraction or generated collision.

Implement a separate collision subsystem.

It must:

1. Extract original map collision information from the appropriate BSP structures.
2. Extract original model collision from `.phy` files.
3. Generate collision geometry when original information is unavailable or unsuitable.
4. Optimize collision geometry without compromising important physical boundaries.

Keep visual geometry and collision geometry separate.

Support configurable collision quality:

- Precise.
- Balanced.
- Optimized.

The precise mode should preserve collision boundaries and original geometry as accurately as Roblox's constraints allow.

Do not indiscriminately simplify or merge surfaces.

### Surf-specific accuracy

This application targets surf maps.

Ramp angles, surface orientation, collision boundaries, and continuity are critical.

A visually accurate map with incorrect collision is not a successful conversion.

Test collision against actual CS:S maps.

Measure geometric deviations wherever practical.

Document limitations and do not claim 1:1 collision accuracy without evidence.

Special geometry such as triggers, clips, and nodraw surfaces should be organized separately and retain relevant physical properties.

Do not generate gameplay scripts.

---

# 11. MODELS AND STATIC PROPS

Implement Source model reconstruction.

Support:

- MDL.
- VVD.
- VTX.
- PHY.

Implement:

- Vertex extraction.
- Index extraction.
- Model assembly.
- UV coordinates.
- Normals.
- Tangents where needed.
- Bone/reference-pose handling.
- Static prop placement.
- Position and rotation conversion.
- Scaling.
- Materials.

### Model collision

Investigate Source `.phy` companion files.

Extract their actual physics collision representations.

Do not confuse visual model geometry with original physics geometry.

When original model collision is unavailable or unsupported, generate collision from appropriate source geometry.

Keep model visuals and collision independent.

Static props must preserve their original placements and transformations.

Animated models may be exported in their reference pose.

Moving objects should remain in their initial map state.

Preserve useful entity metadata as Roblox Attributes or equivalent metadata.

---

# 12. MATERIALS, TEXTURES, WATER, AND OVERLAYS

Implement the visual asset conversion system.

Use VTFEdit Reloaded, VTFLib, and VTFCmd as technical references and potential processing dependencies.

The VTF decoding and conversion implementation should be shared by:

- Material reconstruction.
- Texture previews.
- PNG export.
- Asset Safety Audit.
- Lighting baking.
- Roblox texture export.

Do not create separate incompatible implementations of the same functionality.

### Materials and textures

Support VTF decoding and VMT material interpretation.

Preserve relevant properties, including:

- Base textures.
- Normal maps.
- Transparency.
- Alpha information.
- Surface properties.
- Reflectivity.
- Roughness approximations.
- Emissive properties.
- Material flags.

Resolve asset references automatically.

Support material overrides and missing-texture reports.

Use Roblox-compatible output formats and rendering systems such as SurfaceAppearance where appropriate.

### Overlays and decals

Reconstruct Source overlays and decals.

Preserve their materials, placement, orientation, appearance, and relevant geometry.

### Water

Do not assume Roblox Terrain water can reproduce CS:S water accurately.

CS:S maps frequently use custom water textures and normal maps.

Prioritize textured mesh-based water that preserves:

- Original geometry.
- Texture coordinates.
- Base textures.
- Normal maps.
- Relevant material properties.

Terrain water can be an optional approximation, not a forced replacement.

---

# 13. SOURCE 3D SKYBOXES

This is a particularly important visual requirement.

Do NOT simply convert Source skybox textures into a Roblox Sky object.

Source 3D skyboxes contain actual 3D geometry, usually associated with `sky_camera`, representing a separate miniature environment.

They are used to produce distant surroundings and can conceal other areas of surf maps. Different stages can have their own visual environments.

Implement a dedicated 3D skybox reconstruction subsystem.

Preserve:

- Skybox geometry.
- Scale.
- Position.
- Transformation relative to the playable world.
- Relationships to the playable stages.
- Stage-specific environments.
- Relevant visibility relationships.

Investigate the actual Source implementation and coordinate transformations.

Do not assume all maps use identical skybox layouts.

The resulting Roblox environment must use actual 3D geometry.

A conversion that only recreates the six skybox images is insufficient.

---

# 14. LIGHTING AND TEXTURE ATLAS GENERATION

Implement a configurable lighting system.

The selected approach is hybrid lighting, but the converter should support comparing multiple modes.

### Lighting modes

**None**

Use original material textures without incorporating Source baked lighting.

**Baked**

Extract Source static lighting and incorporate it into exported textures.

**Hybrid**

Combine baked static lighting with Roblox environmental lighting.

The default should be Hybrid, but it must be configurable.

### Texture atlasing

Investigate and implement texture atlasing where beneficial.

The goal is to reduce individual asset counts and organize textures efficiently without introducing excessive memory consumption.

Support:

- Atlas packing.
- UV remapping.
- Multiple atlas pages.
- Resolution limits.
- Configurable texture memory budgets.
- Padding.
- Edge bleeding prevention.
- Material compatibility.
- Lightmap sampling.
- Appropriate handling of normal maps.

Do not assume fewer files automatically means lower GPU memory usage.

Measure actual texture memory requirements.

### Lighting correctness

Pay attention to:

- Color-space differences.
- Lightmap sampling.
- Double-lighting.
- Shadow reproduction.
- Texture brightness.
- Dynamic environmental lighting.
- Atlas resolution.

The system must be tested against real maps.

Do not claim visual accuracy without comparing actual results.

---

# 15. FOG, CUBEMAPS, AND ENVIRONMENTAL EFFECTS

Extract relevant Source environmental properties.

Implement reasonable Roblox-compatible approximations.

### Fog

Extract Source fog settings and calculate appropriate Roblox environmental settings.

Preserve relevant:

- Fog color.
- Start distance.
- End distance.
- Density or equivalent parameters.
- Other available environmental properties.

### Cubemaps

Investigate Source cubemaps and their purpose.

Preserve relevant references and explore Roblox-compatible approximations.

A complete dynamic reflection system is not an initial requirement.

### Environmental effects

Support applicable environmental properties where technically possible.

Document approximations where Roblox cannot reproduce Source behavior directly.

---

# 16. ROBLOX EXPORT AND ORGANIZATION

Implement the Roblox export pipeline.

Research current Roblox-supported formats and constraints before selecting an implementation.

The preferred output organization is:

- Overall map.
- Separate stages.
- Separate bonuses.
- Visual geometry.
- Collision geometry.
- Models and static props.
- Triggers.
- Clips.
- Nodraw geometry.
- Environmental geometry.
- Skyboxes.
- Metadata.

### Automatic chunking

Large maps must be automatically divided into manageable geometry sections.

Use stage-specific VMFs when available.

Otherwise, use spatial organization and appropriate geometric grouping.

Generate an editable `sections.json` manifest so users can rename and reorganize sections without reopening Hammer.

### Roblox compatibility

Research current Roblox limitations concerning:

- Mesh geometry.
- MeshPart usage.
- Texture dimensions.
- Asset sizes.
- Collision fidelity.
- Instance counts.
- Asset references.
- Model serialization.

Implement automatic splitting where required.

Keep visual and collision geometry independent.

Produce a validation report containing:

- Warnings.
- Unsupported materials.
- Oversized assets.
- Excessive geometry.
- Texture budget problems.
- Missing dependencies.
- Other export problems.

### Export formats

Prioritize Roblox-compatible model chunks.

Investigate `.rbxm`, `.rbxlx`, and other appropriate formats.

A complete place export is useful where technically reliable, but must not compromise the primary model export.

Verify that generated files are structurally valid and can actually be used in Roblox Studio.

---

# 17. ROBLOX OPEN CLOUD INTEGRATION

Investigate the current official Roblox Open Cloud API.

I may provide a user-owned API key with appropriate read/write permissions.

Potential functionality includes:

- Uploading generated assets.
- Uploading textures.
- Uploading models.
- Tracking asset IDs.
- Avoiding duplicate uploads.
- Publishing or assembling supported content.
- Providing upload progress and meaningful error reporting.

Research the current documented API endpoints and permission requirements.

Do not assume every asset type or Studio operation is supported by Open Cloud.

Document API limitations honestly.

### Security

- Never request or use Roblox session cookies such as `.ROBLOSECURITY`.
- Never expose API keys in logs.
- Do not hardcode API credentials.
- Provide secure configuration.
- Make uploading optional.
- Keep local export fully functional without an API key or internet connection.

Uploading must require explicit user configuration and authorization.

Local file generation must remain the fundamental export method.

A Roblox Studio plugin can be investigated as a future integration if it materially improves asset assembly, but it is not a mandatory initial requirement.

---

# 18. APPLICATION AND DEVELOPMENT TECHNOLOGY

My development environment is Devin IDE with a Devin Pro plan. I also have VS Code.

Use the available development environment and its tools effectively.

Preferred technology direction:

- C# with a currently supported .NET LTS version.
- CLI as the primary interface.
- Optional locally hosted HTML/CSS/JavaScript interface.
- Self-contained Windows executable.

You may choose a different stack if research demonstrates a substantial advantage. Document the reasoning.

### CLI

The command-line interface should be the primary way of interacting with the application.

Provide intuitive commands for:

- Game discovery.
- Map inspection.
- Asset inspection.
- Texture conversion.
- Asset auditing.
- Conversion.
- Export validation.
- Optional uploading.

The exact commands should be consistent and documented.

### Optional web interface

Investigate a lightweight HTML/CSS/JavaScript interface served directly by the executable.

It should run locally and open in the user's default browser.

Do not introduce Electron or require a separately installed web server.

The CLI must work independently.

### Distribution

The eventual application should be distributable as a self-contained Windows executable or suitable executable package.

The end user must not need to install Visual Studio.

Investigate the appropriate packaging requirements for all dependencies, including BSPSource, VTFEdit-related components, and their required runtimes.

Respect redistribution licenses.

---

# 19. AUTONOMOUS DEVELOPMENT AND PROJECT ROADMAP

This is one of the most important requirements.

I do NOT want to manually provide individual prompts for each implementation phase.

You are responsible for creating and maintaining your own comprehensive development roadmap inside the repository.

Begin with technical research and project specification.

Then create the roadmap, divide the implementation into logical phases and smaller tasks, and begin executing those tasks autonomously.

Do not stop after writing the roadmap.

## Required documentation

Create and maintain at least the following:

### `docs/PROJECT_SPEC.md`

Permanent project requirements, supported functionality, priorities, and non-negotiable restrictions.

### `docs/ROADMAP.md`

The complete implementation roadmap.

This must be the source of truth for development progress and task ordering.

Divide the implementation into logical phases, milestones, and smaller executable tasks.

Every task should contain:

- A clear objective.
- Implementation requirements.
- Dependencies.
- Acceptance criteria.
- Required tests.
- Status.

Use statuses such as:

- Planned.
- In progress.
- Blocked.
- Completed.
- Partially completed.

### `docs/ARCHITECTURE.md`

Application architecture, subsystem responsibilities, data flow, and component relationships.

### `docs/TECHNICAL_RESEARCH.md`

Research findings, Source format specifications, repository analysis, Roblox limitations, dependencies, and technical findings.

### `docs/SOURCE_FORMATS.md`

Documentation of BSP, VMF, VPK, MDL, VVD, VTX, PHY, VTF, and VMT handling.

### `docs/GEOMETRY_AND_COLLISION.md`

Geometry reconstruction, coordinate conversion, mesh generation, collision extraction, optimization, and accuracy requirements.

### `docs/MATERIALS_LIGHTING_SKYBOXES.md`

Material conversion, VTFEdit/VTFLib integration, VTF decoding, VMT handling, texture atlasing, lighting, water, and Source 3D skyboxes.

### `docs/ASSET_AUDIT.md`

Asset inspection, PNG conversion, reporting, policy considerations, and audit limitations.

### `docs/ROBLOX_EXPORT.md`

Roblox-compatible outputs, model organization, chunking, Open Cloud, and platform constraints.

### `docs/DECISIONS.md`

Important technical decisions, alternatives considered, and reasons for the selected approaches.

### `docs/TESTING.md`

Testing methodology, test fixtures, representative maps, regression tests, and validation results.

### `docs/STATUS.md`

Current project progress, completed phases, unfinished work, blockers, and known issues.

### `docs/HANDOFF.md`

A detailed and accurate summary of the current implementation state and exact next steps for continuing in a new conversation.

You may introduce additional documentation when useful.

## Roadmap creation

Do not blindly follow a fixed implementation order if research identifies a better dependency structure.

Create an implementation roadmap based on actual technical dependencies.

It should cover at least these areas:

1. Repository research and technical specification.
2. Application foundation and architecture.
3. BSPSource integration.
4. VTFEdit Reloaded, VTFLib, and VTFCmd research and integration.
5. CS:S game discovery and filesystem support.
6. BSP and VMF parsing.
7. Multiple VMF snapshot comparison and stage organization.
8. Asset discovery and dependency resolution.
9. VTF decoding and batch PNG conversion.
10. VMT parsing and material resolution.
11. Asset Safety Audit.
12. World geometry reconstruction.
13. Original map collision extraction.
14. Generated and optimized collision.
15. MDL, VVD, VTX, and PHY processing.
16. Static prop reconstruction and model collision.
17. Overlays, water, and decals.
18. Source 3D skybox reconstruction.
19. Fog and environmental effects.
20. Lighting extraction and baking.
21. Texture atlas generation and optimization.
22. Roblox-compatible export.
23. Automatic map chunking and organization.
24. CLI and optional web interface.
25. Optional Open Cloud integration.
26. Full integration, real-map testing, optimization, and release.

You may combine or split these phases based on implementation dependencies.

Each phase must contain smaller tasks that can be implemented and independently verified.

Avoid creating enormous phases that cannot reasonably be tested.

## Roadmap execution

After creating the roadmap, immediately begin implementation.

Work through tasks in dependency order.

For every task:

1. Read relevant project documentation.
2. Identify its requirements and dependencies.
3. Mark it in progress.
4. Implement the functionality.
5. Run the appropriate tests.
6. Review the implementation.
7. Fix discovered issues.
8. Record test results.
9. Update relevant documentation.
10. Mark it completed only when its acceptance criteria are genuinely satisfied.
11. Continue to the next available task.

Do not wait for me to provide another implementation prompt after each phase.

Continue working through the roadmap autonomously whenever dependencies are satisfied.

If one task is blocked, continue with independent tasks where appropriate.

Do not skip foundational systems to work on unrelated visual features.

---

# 20. ENGINEERING AND TESTING REQUIREMENTS

### Actual functionality

Never claim a feature works simply because:

- Its class exists.
- Its method exists.
- Its file format header is recognized.
- The project compiles.
- A demonstration file was generated.

A parser must actually parse representative files.

A geometry generator must produce valid geometry.

A collision extractor must demonstrate that it extracts original collision information.

A texture decoder must generate correct image output.

A VMT parser must resolve actual material references.

A PNG batch exporter must successfully convert entire directories of representative VTF files, including recursive folders where requested.

A Roblox exporter must produce structurally valid, usable output.

### Real CS:S testing

Use actual CS:S installations and maps wherever possible.

Use maps that I have permission to convert.

I may provide actual VMF/BSP pairs and representative assets for validation.

Do not assume these files are available before they are supplied.

Until real maps are available, use synthetic fixtures and document the limitations of the testing.

### Regression testing

Maintain representative tests for:

- Brushes.
- Displacements.
- Water.
- Model placements.
- Model collision.
- Materials.
- VTF decoding.
- VMT parsing.
- Normal maps.
- Alpha channels.
- Animated textures.
- Cubemap textures.
- PNG batch conversion.
- Overlays.
- Source 3D skyboxes.
- Fog.
- Lighting.
- Multiple stage VMFs.
- Large maps.
- Roblox export.

Run relevant regression tests when changing foundational subsystems.

### Surf-specific validation

Pay particular attention to:

- Ramp angles.
- Surface orientation.
- Collision boundaries.
- Collision continuity.
- Coordinate scaling.
- Mesh generation accuracy.

Do not sacrifice physical accuracy for unnecessary geometry optimization.

### Performance

Measure:

- Conversion duration.
- Peak memory usage.
- Geometry counts.
- Texture counts.
- Texture memory budgets.
- Export sizes.
- Asset upload sizes where applicable.

Implement caching, parallel processing, and optimizations where justified by profiling.

Do not optimize blindly.

---

# 21. DEVELOPMENT INDEPENDENCE AND CONTEXT MANAGEMENT

You are expected to make reasonable technical decisions independently.

Do not repeatedly ask me to choose implementation details that can be determined through research, experimentation, or engineering judgment.

When multiple approaches are viable:

1. Research the alternatives.
2. Test them where practical.
3. Choose the most appropriate approach.
4. Record the reasoning in `DECISIONS.md`.

Only request user input when a genuinely necessary decision or user-provided resource blocks progress.

### Documentation consistency

Keep documentation synchronized with actual implementation.

Never allow the roadmap to claim functionality is completed when it is not.

Update `HANDOFF.md` and `STATUS.md` regularly, especially after completed milestones.

### New conversations

The project must be resumable across separate Devin conversations and context windows.

When continuing work in a new conversation, first read:

1. `docs/PROJECT_SPEC.md`
2. `docs/ROADMAP.md`
3. `docs/STATUS.md`
4. `docs/HANDOFF.md`
5. Relevant technical documentation.

Then inspect the actual repository state.

Determine the real implementation status, identify the last completed task, and continue from the next appropriate task.

Do not unnecessarily repeat completed work or replace functioning implementations without justification.

If a context or execution limit is approaching, leave the repository in a clean, documented, resumable state.

Do not claim background work will continue after the current execution ends.

---

# 22. FINAL OBJECTIVE

The final result should be a functional, reliable Counter-Strike: Source to Roblox map conversion application.

The most important priorities are:

1. Accurate world geometry.
2. Accurate original and generated collision.
3. Surf ramp and surface accuracy.
4. Static prop and model reconstruction.
5. Materials and textures.
6. Reliable VTF and VMT processing.
7. Source 3D skyboxes.
8. Lighting and water.
9. Asset Safety Audit.
10. Organized Roblox exports.
11. Optional Roblox Open Cloud integration.

The application should eventually allow a user to supply an authorized CS:S map, automatically decompile BSP files through BSPSource when necessary, discover its dependencies, convert and inspect VTF textures, optionally audit its assets, reconstruct geometry and collision, and generate organized Roblox-compatible output.

Users should also be able to independently use Studshift to batch-convert folders of VTF textures into PNG files without performing a complete map conversion.

The project is not complete until the core conversion pipeline works against actual CS:S maps and the generated output can be successfully used in Roblox Studio.

**Begin by researching the repositories and technical formats, creating the documentation, and generating the complete development roadmap. Once the roadmap is established, immediately start implementing it. Do not wait for another prompt from me to begin the next phase.**