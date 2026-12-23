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

    public static UploadPlan Plan(
        string visuals, VisualReport report, string mapName, bool texturedGlass, IReadOnlyList<string>? skip = null)
    {
        var textures = new Dictionary<string, UploadItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in report.Meshes.Where(m => m.Texture != null && (texturedGlass || !m.Glass)).Select(m => m.Texture!)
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
        var models = report.Meshes.Chunk(MeshesPerModel).Select((meshes, i) =>
        {
            var item = new UploadItem("Model", $"{mapName} meshes {i + 1} ({meshes.Length} meshes)", $"{mapName}_{i + 1}.glb",
                "model/gltf-binary", Glb.Extract(gltf, bin, [.. meshes.Select(m => m.Name)]));
            return (item, (IReadOnlyList<VisualMesh>)meshes);
        }).ToList();

        // Identical files under two names are one upload.
        return new UploadPlan([.. textures.Values.DistinctBy(i => i.Key)], models) { Textures = textures, Sky = sky };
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
            if not (found and found:FindFirstChild("StudshiftOrigin") and not found:FindFirstChild("Visuals")) then return end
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
                if (m.Places is { } places)
                    meshes.Append(",{").AppendJoin(',', places.Select(p => "{" + string.Join(",", p.Select(N)) + "}")).Append('}');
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
            // Under the lighting script, which moves its children into Lighting when the map runs.
            sky.Insert(0, "\t\tlocal holder = map:FindFirstChild(\"LightingScript\") or game:GetService(\"Lighting\")\n"
                + "\t\tlocal old = holder:FindFirstChild(\"StudshiftSky\")\n\t\tif old then old:Destroy() end\n"
                + "\t\tlocal sky = Instance.new(\"Sky\")\n\t\tsky.Name = \"StudshiftSky\"\n\t\tsky.CelestialBodiesShown = false\n");
            sky.Append("\t\tsky.Parent = holder\n")
                .Append("\t\tlocal lighting = game:GetService(\"Lighting\")\n\t\tif holder ~= lighting then\n")
                .Append("\t\t\tlocal shown = lighting:FindFirstChild(\"StudshiftSky\")\n\t\t\tif shown then shown:Destroy() end\n")
                .Append("\t\t\tsky:Clone().Parent = lighting\n\t\tend\n");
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

            -- name = {x, y, z, image, r, g, b, transparency, alphaMode, glass, sx, sy, sz, doubleSided, glow, props}
            -- A prop mesh is copied to each CFrame in props; x, y, z are only used without it.
            local meshes = {
            {{meshes}}}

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
            		local x, y, z, image, r, g, b, transparency, alphaMode, glass, sx, sy, sz, doubleSided, glow, props = table.unpack(m)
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
            			-- Full strength Neon is a flat solid sheet, so water is dimmed and let through.
            			if glow and alphaMode == "BLEND" then
            				part.Color, part.Transparency = color:Lerp(Color3.new(), 0.3), 0.5
            			end
            			part.Color = color
            		elseif alphaMode == "OPAQUE" and color == Color3.new(1, 1, 1) and not glow then
            			part.TextureID = texture
            		else
            			-- A SurfaceAppearance is what makes see-through and tinted textures work.
            			local ok, problem = pcall(function()
            				local key = table.concat({ texture, alphaMode, color:ToHex(), tostring(glow) }, " ")
            				if not surfaces[key] then
            					local surface = Instance.new("SurfaceAppearance")
            					surface.ColorMap = texture
            					surface.AlphaMode = if alphaMode == "OPAQUE" then Enum.AlphaMode.Overlay else Enum.AlphaMode.Transparency
            					surface.Color = color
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
            				surfaces[key]:Clone().Parent = part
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
            				copy.CFrame = origin * CFrame.new(table.unpack(c)) * turn
            				copy.Parent = folder
            			end
            		else
            			part.CFrame = origin * CFrame.new(x, y, z) * turn
            			part.Parent = folder
            		end
            	end
            	model:Destroy()
            end
            folder.Parent = map
            do -- sky
            {{sky}}
            end
            do -- glow
            {{bloom}}
            end

            local missing = 0
            for name in meshes do
            	missing += 1
            	warn("Mesh not found in the uploaded models:", name)
            end
            -- The collision parts are hidden once every mesh is there.
            if missing == 0 and {{(models.Count == plan.Models.Count ? "true" : "false")}} then
            	local props = {{(plan.Models.Any(x => x.Meshes.Any(v => v.Places != null)) ? "nil" : "map:FindFirstChild(\"Props\")")}}
            	for _, part in map:GetDescendants() do
            		if part:IsA("BasePart") and not part:IsDescendantOf(folder) and not (props and part:IsDescendantOf(props)) then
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
