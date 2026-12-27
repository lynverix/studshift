using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Studshift.Core.Roblox;

/// <summary>One asset to create. The key is its type and content, so unchanged data is never sent twice.</summary>
public sealed record UploadItem(string AssetType, string Label, string FileName, string ContentType, byte[] Data)
{
    public string Key => $"{AssetType}:{Convert.ToHexString(SHA256.HashData(Data))}";
}

public sealed record UploadPlan(IReadOnlyList<UploadItem> Images, IReadOnlyList<(UploadItem Item, IReadOnlyList<VisualMesh> Meshes)> Models)
{
    /// <summary>Texture file to its image.</summary>
    public required IReadOnlyDictionary<string, UploadItem> Textures { get; init; }
    public bool Baked { get; init; }
    /// <summary>Lowest then highest corner of each sky room, in studs.</summary>
    /// <summary>One entry per sky room: how far down the 3D skybox goes while the camera is in it.</summary>
    public IReadOnlyList<double> Rooms { get; init; } = [];
    public IReadOnlyList<double[]> RoomTree { get; init; } = [];
    /// <summary>Roblox Sky property to its picture.</summary>
    public IReadOnlyDictionary<string, UploadItem> Sky { get; init; } = new Dictionary<string, UploadItem>();
    public IEnumerable<UploadItem> Items => Images.Concat(Models.Select(m => m.Item));
}

public enum UploadAnswer { Yes, No, All, Quit }

/// <summary>
/// Turns a visual export into uploads and a Studio command-bar script. A script is used because
/// reading mesh IDs back from Roblox needs a broader key permission than uploading does.
/// </summary>
public static class MapUpload
{
    public const int MeshesPerModel = 40;

    // The meshes carry the map's own light, so Roblox must show them evenly and add none of its own.
    private const string BakedScript = """
        do -- baked lighting
        	local l = game:GetService("Lighting")
        	for _, c in l:GetChildren() do
        		if c:IsA("ColorCorrectionEffect") or c:IsA("Atmosphere") then c:Destroy() end
        	end
        	local script = map:FindFirstChild("LightingScript")
        	if not (script and script.Source:find("-- Studshift: CS:S lighting", 1, true)) then
        		l.Ambient, l.OutdoorAmbient, l.Brightness = Color3.new(1, 1, 1), Color3.new(1, 1, 1), 0
        		l.EnvironmentDiffuseScale, l.EnvironmentSpecularScale, l.ExposureCompensation = 0, 0, 0
        	end
        	for _, d in map:GetDescendants() do
        		if d:IsA("Light") then d.Enabled = false end
        	end
        end
        """;

    // Scripts do not run while editing, so the values LightingScript sets are read from its source and set here.
    private const string ApplyLightingScript = """
        do -- run LightingScript
        	local l = game:GetService("Lighting")
        	local script = map:FindFirstChild("LightingScript")
        	if script then
        		for property, value in script.Source:gmatch("l%.(%w+) = ([^\n]+)") do
        			local r, g, b = value:match("^Color3%.fromRGB%((%d+), (%d+), (%d+)%)")
        			local set = if r then Color3.fromRGB(tonumber(r), tonumber(g), tonumber(b)) elseif value == "true" then true
        				elseif value == "false" then false else tonumber(value)
        			if set ~= nil then l[property] = set end
        		end
        		for _, c in script:GetChildren() do
        			if not l:FindFirstChild(c.Name) then c:Clone().Parent = l end
        		end
        	end
        end
        """;

    // Writes Lighting as it now is into the map, so the map carries it into any other place.
    private const string SaveLightingScript = """
        do -- save LightingScript
        	local l = game:GetService("Lighting")
        	local ok, problem = pcall(function()
        		local lines = { 'local l = game:GetService("Lighting")', "" }
        		for _, property in { "Ambient", "Brightness", "ColorShift_Bottom", "ColorShift_Top", "EnvironmentDiffuseScale",
        			"EnvironmentSpecularScale", "GlobalShadows", "OutdoorAmbient", "ClockTime", "GeographicLatitude",
        			"ExposureCompensation", "FogColor", "FogEnd", "FogStart" } do
        			local v = l[property]
        			local text = if typeof(v) == "Color3"
        				then string.format("Color3.fromRGB(%d, %d, %d)", math.round(v.R * 255), math.round(v.G * 255), math.round(v.B * 255))
        				else tostring(v)
        			table.insert(lines, "l." .. property .. " = " .. text)
        		end
        		for _, line in { "", "-- Lighting children", "for _, child in script:GetChildren() do", "\tlocal old = l:FindFirstChild(child.Name)",
        			"\tif old then old:Destroy() end", "\tchild.Parent = l", "end", "" } do
        			table.insert(lines, line)
        		end
        		local before = map:FindFirstChild("LightingScript")
        		if before and before.Source:find("-- Studshift: CS:S lighting", 1, true) then
        			table.insert(lines, 2, "-- Studshift: CS:S lighting")
        		end
        		local new = Instance.new("Script")
        		new.Name = "LightingScript"
        		new.Source = table.concat(lines, "\n")
        		for _, c in l:GetChildren() do
        			local copy = c:Clone()
        			if copy then copy.Parent = new end
        		end
        		local old = map:FindFirstChild("LightingScript")
        		new.Parent = map
        		if old then old:Destroy() end
        	end)
        	if ok then print("Studshift: lighting set and LightingScript saved in the map")
        	else warn("LightingScript could not be saved. If Studio asked about script injection, allow it for this plugin.", problem) end
        end
        """;

    /// <summary>
    /// Adds the one client script a map with sky rooms needs. Roblox has no surface that shows the sky and hides
    /// what is behind it, so whatever cannot be seen from the camera's room is hidden on that player's screen.
    /// </summary>
    private static string RoomScript(IReadOnlyList<double> drops, IReadOnlyList<double[]> tree)
    {
        var nodes = string.Join('\n', tree.Select(n =>
            "\t{ " + string.Join(", ", n.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))) + " },"));
        var lower = string.Join(", ", drops.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)));
        return $$"""
            do -- sky rooms
            	local ok, problem = pcall(function()
            		local new = Instance.new("Script")
            		new.Name = "SkyRooms"
            		new.RunContext = Enum.RunContext.Client
            		-- The water parts are gone once the map runs, so the script carries a list of them.
            		local origin, water = map.StudshiftOrigin.CFrame, {}
            		for _, p in map:GetDescendants() do
            			if p:IsA("BasePart") and p.Name == "{{TerrainWater.PartName}}" then
            				local wedge = p:IsA("WedgePart") or (p:IsA("Part") and p.Shape == Enum.PartType.Wedge)
            				table.insert(water, string.format("\t{ CFrame.new(%s), Vector3.new(%s), %s },",
            					tostring(origin:ToObjectSpace(p.CFrame)), tostring(p.Size), tostring(wedge)))
            			end
            		end
            		local source = [==[
            -- Written by Studshift. Shows only the part of the map the camera is in, so the sky fills the walls of a sky box.
            -- It changes only what this player sees, and only does work when the camera goes in or out.
            local map = script.Parent
            local origin = map:WaitForChild("StudshiftOrigin")
            local visuals = map:WaitForChild("Visuals")
            -- The planes that divide the rooms: {x, y, z, distance, front, back}. The last one is the first to be tested.
            local tree = {
            {{nodes}}
            }
            -- How far down the 3D skybox goes in each room, so its ground is never inside a stage.
            local drops = { {{lower}} }
            local current = -1
            -- Where the 3D skybox was built, and which particles the map had switched on.
            local home, emitting = {}, {}

            local function find(at)
            	local n = #tree - 1
            	repeat
            		local t = tree[n + 1]
            		n = if at.X * t[1] + at.Y * t[2] + at.Z * t[3] >= t[4] then t[5] else t[6]
            	until n < 0
            	return -1 - n
            end

            -- Optional: what is inside this script's folder "Room1" (or "Room0", the main map) is in Lighting while the camera is
            -- in that room: a Sky, Atmosphere, Bloom and so on. An attribute on the folder named after a Lighting property,
            -- such as FogEnd or Ambient, sets that property. Everything goes back when the camera leaves.
            local lighting = game:GetService("Lighting")
            local added, removed, before = {}, {}, {}
            local function light(room)
            	for _, c in added do c:Destroy() end
            	for _, c in removed do c.Parent = lighting end
            	for property, value in before do lighting[property] = value end
            	added, removed, before = {}, {}, {}
            	local look = script:FindFirstChild("Room" .. room)
            	if not look then return end
            	for _, c in look:GetChildren() do
            		for _, old in lighting:GetChildren() do
            			if old.ClassName == c.ClassName and not table.find(added, old) then
            				old.Parent = nil
            				table.insert(removed, old)
            			end
            		end
            		local copy = c:Clone()
            		copy.Parent = lighting
            		table.insert(added, copy)
            	end
            	for property, value in look:GetAttributes() do
            		local ok, old = pcall(function() return lighting[property] end)
            		if ok and pcall(function() lighting[property] = value end) then before[property] = old end
            	end
            end

            local function show(part)
            	if part:IsA("BasePart") then
            		-- Room -1 is the 3D skybox, which is seen from everywhere.
            		local room = part:GetAttribute("Room") or 0
            		part.LocalTransparencyModifier = if room == current or room == -1 then 0 else 1
            		if room == -1 and current >= 0 then
            			home[part] = home[part] or part.CFrame
            			part.CFrame = home[part] + origin.CFrame:VectorToWorldSpace(Vector3.new(0, drops[current + 1], 0))
            		end
            	end
            end

            -- Terrain water is not a part either, so this player's copy only holds the water of the camera's room.
            -- {place from StudshiftOrigin, size, is a wedge}
            local water = {
            --WATER--
            }
            local terrain = workspace.Terrain

            local function fill(box, material)
            	local at = origin.CFrame * box[1]
            	if box[3] then terrain:FillWedge(at, box[2], material) else terrain:FillBlock(at, box[2], material) end
            end

            local function pour()
            	if #water == 0 or current < 0 then return end
            	-- White and clear, because far-off water is drawn solid in this colour.
            	terrain.WaterColor = Color3.new(1, 1, 1)
            	terrain.WaterTransparency = 1
            	-- Reflections put the blue of the sky on it.
            	terrain.WaterReflectance = 0
            	for _, box in water do
            		if find(box[1].Position) ~= current then fill(box, Enum.Material.Air) end
            	end
            	for _, box in water do
            		if find(box[1].Position) == current then fill(box, Enum.Material.Water) end
            	end
            end

            -- Smoke and fire are not parts, so they are switched off in the other rooms.
            local function emit(emitter)
            	if not emitter:IsA("ParticleEmitter") or not emitter.Parent:IsA("BasePart") then return end
            	if emitting[emitter] == nil then emitting[emitter] = emitter.Enabled end
            	local here = find(origin.CFrame:PointToObjectSpace(emitter.Parent.Position)) == current
            	emitter.Enabled = here and emitting[emitter]
            	if not here then emitter:Clear() end
            end

            local function update()
            	local at = origin.CFrame:PointToObjectSpace(workspace.CurrentCamera.CFrame.Position)
            	local room = find(at)
            	if room == current then return end
            	current = room
            	for _, part in visuals:GetDescendants() do show(part) end
            	for _, c in map:GetDescendants() do emit(c) end
            	light(room)
            	pour()
            end

            visuals.DescendantAdded:Connect(show)
            map.DescendantAdded:Connect(emit)
            update()
            -- The map's own water can reach this player after the first pour.
            for _, seconds in { 1, 3, 8, 20 } do task.delay(seconds, pour) end
            game:GetService("RunService"):BindToRenderStep("StudshiftSkyRooms", Enum.RenderPriority.Camera.Value + 1, update)
            ]==]
            		new.Source = string.gsub(source, "%-%-WATER%-%-", function() return table.concat(water, "\n") end)
            		-- Folders the user filled in stay when the script is made again.
            		local old = map:FindFirstChild("SkyRooms")
            		for room = 0, {{drops.Count - 1}} do
            			local look = old and old:FindFirstChild("Room" .. room)
            			if not look then
            				look = Instance.new("Folder")
            				look.Name = "Room" .. room
            			end
            			look.Parent = new
            		end
            		if old then old:Destroy() end
            		new.Parent = map
            	end)
            	if not ok then warn("SkyRooms could not be added. If Studio asked about script injection, allow it for this plugin.", problem) end
            end
            """;
    }

    public static UploadPlan Plan(
        string visuals, VisualReport report, string mapName, bool texturedGlass, IReadOnlyList<string>? skip = null, bool scenery = true)
    {
        // Bundled apart from the map, so leaving the scenery out or taking it back does not change the other files.
        bool IsScenery(VisualMesh m) => m.Name.StartsWith(VisualExport.SceneryPrefix, StringComparison.Ordinal);
        var used = report.Meshes.Where(m => !IsScenery(m)).Chunk(MeshesPerModel).ToList();
        if (scenery) used.AddRange(report.Meshes.Where(IsScenery).Chunk(MeshesPerModel));
        var textures = new Dictionary<string, UploadItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in used.SelectMany(m => m).Where(m => m.Texture != null && (texturedGlass || !m.Glass)).Select(m => m.Texture!)
                     .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (skip?.Any(s => file.Contains(s, StringComparison.OrdinalIgnoreCase)) == true) continue;
            var name = NameFilter.Clean(Path.GetFileNameWithoutExtension(file));
            textures[file] = new UploadItem("Image", file, name + ".png", "image/png", File.ReadAllBytes(Path.Combine(visuals, file)));
        }

        var sky = new Dictionary<string, UploadItem>();
        foreach (var (property, file) in report.Sky ?? [])
        {
            if (skip?.Any(s => file.Contains(s, StringComparison.OrdinalIgnoreCase)) == true) continue;
            sky[property] = textures[file] = new UploadItem("Image", file, $"{mapName}_{property}.png", "image/png",
                File.ReadAllBytes(Path.Combine(visuals, file)));
        }

        var gltfFile = Directory.GetFiles(visuals, "*.gltf").Single();
        var gltf = JsonNode.Parse(File.ReadAllText(gltfFile))!;
        var bin = File.ReadAllBytes(Path.ChangeExtension(gltfFile, ".bin"));
        var models = used.Select((meshes, i) =>
        {
            var item = new UploadItem("Model", $"{mapName} meshes {i + 1} ({meshes.Length} meshes)", $"{mapName}_{i + 1}.glb",
                "model/gltf-binary", Glb.Extract(gltf, bin, [.. meshes.Select(m => m.Name)]));
            return (item, (IReadOnlyList<VisualMesh>)meshes);
        }).ToList();

        // Identical files under two names are one upload.
        return new UploadPlan([.. textures.Values.DistinctBy(i => i.Key)], models) { Textures = textures, Sky = sky, Baked = report.Baked, Rooms = report.RoomDrops ?? [], RoomTree = report.RoomTree ?? [] };
    }

    /// <summary>
    /// Uploads what is not in <paramref name="ids"/> yet. <paramref name="saved"/> runs after every asset so no ID is lost.
    /// Stops after three failures in a row, or at once if the account is moderated. Returns the failures.
    /// </summary>
    public static async Task<List<string>> RunAsync(
        IEnumerable<UploadItem> items, Dictionary<string, long> ids, Func<UploadItem, bool?> confirm,
        Func<UploadItem, Task<long>> upload, Action<UploadItem> saved)
    {
        var failures = new List<string>();
        var inARow = 0;
        foreach (var item in items)
        {
            if (ids.ContainsKey(item.Key)) continue;
            var answer = confirm(item);
            if (answer is null) break;
            if (answer == false) continue;
            try
            {
                ids[item.Key] = await upload(item);
                inARow = 0;
                saved(item);
            }
            catch (Exception e) when (e is OpenCloudException or HttpRequestException)
            {
                failures.Add($"{item.Label}: {e.Message}");
                if (++inARow == 3 || e.Message.Contains("moderat", StringComparison.OrdinalIgnoreCase)) break;
            }
        }
        return failures;
    }

    /// <summary>Asks about one asset. Returns the answer and the name to give it on Roblox.</summary>
    public static (UploadAnswer Answer, string Name) Ask(UploadItem item, Func<string?> read, Action<string> write)
    {
        var name = Path.GetFileNameWithoutExtension(item.FileName);
        while (true)
        {
            write($"Upload {item.AssetType} {item.Label} as \"{name}\"? [y]es, [n]o, [r]ename, [a]ll, [q]uit: ");
            switch (read()?.Trim().ToLowerInvariant())
            {
                case "y": return (UploadAnswer.Yes, name);
                case "n": return (UploadAnswer.No, name);
                case "a": return (UploadAnswer.All, name);
                case null or "q": return (UploadAnswer.Quit, name);
                case "r":
                    write("New name: ");
                    if (read()?.Trim() is { Length: > 0 } typed) name = typed;
                    break;
            }
        }
    }

    /// <summary>The mesh IDs finish.lua printed to a Studio log, for the upload whose first model is <paramref name="model"/>.</summary>
    public static long[] MeshIds(IEnumerable<string> log, long model)
    {
        var mark = $"STUDSHIFT_MESHES {model} ";
        return [.. log.Where(l => l.Contains("CreatorOutput") && l.Contains(mark))
            .SelectMany(l => l[(l.IndexOf(mark, StringComparison.Ordinal) + mark.Length)..].Trim().Split(','))
            .Select(t => long.TryParse(t, out var id) ? id : 0).Where(id => id > 0).Distinct()];
    }

    /// <summary>
    /// A local Studio plugin (.rbxmx) that runs <paramref name="script"/> when a place holding the map is
    /// opened and has no visuals yet. It stays quiet in every other place and while the game is running.
    /// </summary>
    public static byte[] Plugin(string mapName, string script)
    {
        var name = new string([.. mapName.Where(c => c >= ' ' && c != '"' && c != '\\')]);
        var source = $"""
            -- Written by Studshift. Delete this file, or untick the box in Studshift, to remove it.
            if game:GetService("RunService"):IsRunning() then return end
            task.wait(3)
            local found = workspace:FindFirstChild("{name}")
            if not (found and found:FindFirstChild("StudshiftOrigin")) then return end
            if found:FindFirstChild("Visuals") then
            	-- Finished before: only put back a missing LightingScript.
            	if not found:FindFirstChild("LightingScript") then
            		local map = found
            		{SaveLightingScript}
            	end
            	return
            end
            print("Studshift: adding textures and models to {name}. Save the place when it finishes.")

            {script}
            """;
        using var bytes = new MemoryStream();
        RobloxModelWriter.Write(bytes, new RobloxInstance("Script", "Studshift") { Source = source });
        return bytes.ToArray();
    }

    public static string Script(string mapName, UploadPlan plan, IReadOnlyDictionary<string, long> ids)
    {
        static string N(double v) => Math.Round(v, 4).ToString(CultureInfo.InvariantCulture);
        static string Quote(string s) => "\"" + new string([.. s.Where(c => c >= ' ')]).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        var models = new List<long>();
        var meshes = new StringBuilder();
        foreach (var (item, list) in plan.Models)
        {
            if (!ids.TryGetValue(item.Key, out var model)) continue;
            models.Add(model);
            foreach (var m in list)
            {
                var image = m.Texture != null && plan.Textures.TryGetValue(m.Texture, out var texture)
                    && ids.TryGetValue(texture.Key, out var id) ? id : 0;
                var color = m.Color ?? [1, 1, 1];
                // Without its picture a textured mesh stays Roblox's default grey.
                if (m.Texture != null && image == 0 && !m.Glass) color = [0.64, 0.64, 0.65];
                meshes.Append($"\t[{Quote(m.Name)}] = {{{string.Join(",", m.Center.Select(N))},{image},{string.Join(",", color.Select(N))},")
                    .Append($"{N(1 - m.Alpha)},{Quote(m.AlphaMode)},{(m.Glass ? "true" : "false")},{string.Join(",", m.Size.Select(N))},")
                    .Append($"{(m.DoubleSided ? "true" : "false")},{(m.Glow ? "true" : "false")}");
                if (plan.Rooms.Count > 0) meshes.Append($",{m.Room}");
                if (m.Places is { } places)
                    meshes.Append(",{").AppendJoin(',', places.Select((p, i) => "{" + string.Join(",", p.Select(N))
                        + (m.PlaceRooms is { } inside ? $",{inside[i]}" : "") + "}")).Append('}');
                meshes.Append("},\n");
            }
        }

        var sky = new StringBuilder();
        foreach (var (property, item) in plan.Sky)
        {
            // Two faces with the same picture are uploaded once.
            var file = plan.Images.First(image => image.Key == item.Key);
            if (ids.TryGetValue(file.Key, out var id)) sky.Append($"\t\tsky.{property} = \"rbxassetid://{id}\"\n");
        }
        if (sky.Length > 0)
        {
            sky.Insert(0, "\t\tlocal lighting = game:GetService(\"Lighting\")\n"
                + "\t\tlocal old = lighting:FindFirstChild(\"StudshiftSky\")\n\t\tif old then old:Destroy() end\n"
                + "\t\tlocal sky = Instance.new(\"Sky\")\n\t\tsky.Name = \"StudshiftSky\"\n\t\tsky.CelestialBodiesShown = false\n");
            sky.Append("\t\tsky.Parent = lighting\n");
        }

        // Roblox only draws the halo around Neon and emissive surfaces when Lighting has a bloom.
        var bloom = plan.Models.Any(x => x.Meshes.Any(v => v.Glow))
            ? "\t\tlocal lighting = game:GetService(\"Lighting\")\n\t\tif not lighting:FindFirstChildOfClass(\"BloomEffect\") then\n"
                + "\t\t\tlocal bloom = Instance.new(\"BloomEffect\")\n\t\t\tbloom.Intensity, bloom.Size, bloom.Threshold = 0.4, 24, 1.2\n"
                + "\t\t\tbloom.Parent = lighting\n\t\tend\n"
            : "";

        return $$"""
            -- Studshift: paste into the Studio command bar after inserting {{mapName}}.rbxm.
            local InsertService = game:GetService("InsertService")
            local map = workspace:FindFirstChild({{Quote(mapName)}})
            assert(map, "Insert the collision model first: it must be in Workspace")
            -- Everything is placed relative to this part, so the model may have been moved.
            local reference = map:FindFirstChild("StudshiftOrigin")
            assert(reference, "This collision model is from an older version; delete it and insert the new one")
            local origin = reference.CFrame
            assert(not map:FindFirstChild("Visuals"), "Visuals already exists; delete that folder to run again")

            -- name = {x, y, z, image, r, g, b, transparency, alphaMode, glass, sx, sy, sz, doubleSided, glow{{(plan.Rooms.Count > 0 ? ", room" : "")}}, props}
            -- A prop mesh is copied to each CFrame in props; x, y, z are only used without it.
            local meshes = {
            {{meshes}}}

            -- A map built with terrain water fills its own water when it loads, so these are left out of it.
            local water = { {{string.Join(", ", plan.Models.SelectMany(x => x.Meshes).Where(m => m.Water).Select(m => $"[{Quote(m.Name)}] = true"))}} }
            local terrain = map:FindFirstChild("{{TerrainWater.ScriptName}}") ~= nil

            -- Meshes uploaded through Open Cloud are stored turned half way round; this turns them back.
            local turn = CFrame.Angles(0, math.pi, 0)

            -- Studio uploads a texture pack for each SurfaceAppearance it builds and limits how often,
            -- so parts that look alike get copies of one.
            local surfaces = {}

            local folder = Instance.new("Folder")
            folder.Name = "Visuals"
            local resized = 0
            for _, id in { {{string.Join(", ", models)}} } do
            	local model = InsertService:LoadAsset(id)
            	for _, part in model:GetDescendants() do
            		local m = part:IsA("MeshPart") and meshes[part.Name]
            		if not m then continue end
            		meshes[part.Name] = nil
            		if terrain and water[part.Name] then continue end
            		local x, y, z, image, r, g, b, transparency, alphaMode, glass, sx, sy, sz, doubleSided, glow, {{(plan.Rooms.Count > 0 ? "room, " : "")}}props = table.unpack(m)
            		local color = Color3.new(r, g, b)
            		part.Anchored, part.CanCollide, part.CanTouch, part.CanQuery, part.CastShadow = true, false, false, false, false
            		-- Roblox may rescale meshes on upload, so the size is set as well as the position.
            		local size = Vector3.new(sx, sy, sz):Max(Vector3.one * 0.001)
            		if (part.Size - size).Magnitude > 0.1 then resized += 1 end
            		part.Size = size
            		part.Transparency = transparency
            		local texture = if image ~= 0 then "rbxassetid://" .. image else nil
            		if glass and not texture then
            			part.Material = Enum.Material.Glass
            			part.Color = color
            			part.Transparency = 0.6
            		elseif not texture then
            			if glow then part.Material = Enum.Material.Neon end
            			-- Water: a clear, faintly shiny surface in the map's water colour.
            			if alphaMode == "BLEND" and not glow then
            				part.Material, part.Reflectance = Enum.Material.SmoothPlastic, 0.1
            				color = color:Lerp(Color3.fromRGB(60, 85, 90), 0.5)
            			end
            			part.Color = color
            		elseif alphaMode == "OPAQUE" and color == Color3.new(1, 1, 1) and not glow then
            			part.TextureID = texture
            		else
            			-- A SurfaceAppearance is what makes see-through and tinted textures work.
            			local ok, problem = pcall(function()
            				local key = table.concat({ texture, alphaMode, tostring(glow) }, " ")
            				if not surfaces[key] then
            					local surface = Instance.new("SurfaceAppearance")
            					surface.ColorMap = texture
            					surface.AlphaMode = if alphaMode == "OPAQUE" then Enum.AlphaMode.Overlay else Enum.AlphaMode.Transparency
            					if glow then
            						-- The picture is its own mask: bright areas glow. Only Studio may set it.
            						local lit, why = pcall(function()
            							surface.EmissiveMaskContent = Content.fromUri(texture)
            							surface.EmissiveStrength = 1
            						end)
            						if not lit then warn(part.Name, "could not be made to glow:", why) end
            					end
            					surfaces[key] = surface
            				end
            				local copy = surfaces[key]:Clone()
            				copy.Color = color
            				copy.Parent = part
            			end)
            			if not ok then
            				warn(part.Name, "SurfaceAppearance failed:", problem)
            				part.TextureID = texture
            			end
            		end
            		if doubleSided then
            			local ok, problem = pcall(function() part.DoubleSided = true end)
            			if not ok then warn(part.Name, "could not be made double sided:", problem) end
            		end
            		if props then
            			for _, c in props do
            				local copy = part:Clone()
            				copy.CFrame = origin * CFrame.new(table.unpack(c, 1, 12)) * turn
            				copy:SetAttribute("Room", c[13])
            				copy.Parent = folder
            			end
            		else
            			part.CFrame = origin * CFrame.new(x, y, z) * turn
            			{{(plan.Rooms.Count > 0 ? "part:SetAttribute(\"Room\", room)" : "")}}
            			part.Parent = folder
            		end
            	end
            	model:Destroy()
            end
            folder.Parent = map
            {{ApplyLightingScript}}
            do -- sky
            {{sky}}
            end
            do -- glow
            {{bloom}}
            end
            {{(plan.Baked ? BakedScript : "")}}
            {{SaveLightingScript}}
            {{(plan.Rooms.Count > 0 ? RoomScript(plan.Rooms, plan.RoomTree) : "")}}

            local missing = 0
            for name in meshes do
            	missing += 1
            	warn("Mesh not found in the uploaded models:", name)
            end
            -- The collision parts are hidden once every mesh is there.
            if missing == 0 and {{(models.Count == plan.Models.Count ? "true" : "false")}} then
            	local props = {{(plan.Models.Any(x => x.Meshes.Any(v => v.Places != null)) ? "nil" : "map:FindFirstChild(\"Props\")")}}
            	for _, part in map:GetDescendants() do
            		if part:IsA("BasePart") and not part:IsDescendantOf(folder) and not (props and part:IsDescendantOf(props)) and part.Parent.Name ~= "{{BeamExport.FolderName}}" and part.Name ~= "{{TerrainWater.PartName}}" then
            			part.Transparency = 1
            		end
            	end
            end
            print("Studshift: placed", #folder:GetChildren(), "mesh parts, meshes missing", missing, "resized", resized)

            -- Listed for "upload --open-use --mesh-ids"; Studio cuts long log lines, so a few at a time.
            local listed, seen = {}, {}
            for _, part in folder:GetDescendants() do
            	local id = part:IsA("MeshPart") and part.MeshId:match("%d+")
            	if id and not seen[id] then
            		seen[id] = true
            		table.insert(listed, id)
            	end
            end
            for n = 1, #listed, 40 do
            	print("STUDSHIFT_MESHES {{models.FirstOrDefault()}} " .. table.concat(listed, ",", n, math.min(n + 39, #listed)))
            end

            """;
    }
}
