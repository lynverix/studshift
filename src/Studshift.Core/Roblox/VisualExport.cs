using System.Net;
using System.Text;
using System.Text.Json;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Imaging;

namespace Studshift.Core.Roblox;

/// <summary>Color and Alpha are what the material asks for on top of its texture, in display space.</summary>
public sealed record VisualMesh(
    string Name, string Material, int Triangles, double[] Center, double[] Size,
    string? Texture = null, string AlphaMode = "OPAQUE", double[]? Color = null, double Alpha = 1, bool Glass = false,
    bool DoubleSided = false, List<double[]>? Places = null, string? Model = null, bool Glow = false);

public sealed record VisualTexture(string File, string Source, bool Replaced, List<string> Materials, int Surfaces);

public sealed record VisualReport(
    int Surfaces, int Triangles, int Displacements, List<VisualMesh> Meshes,
    List<VisualTexture> Textures, List<string> Missing, List<string>? NotApplied = null, Dictionary<string, string>? Sky = null);

/// <summary>
/// Visual geometry as glTF with external PNG textures, in studs and Roblox axes. Nothing is uploaded.
/// Every texture packed into the map is also written out, so all of them can be reviewed first.
/// </summary>
public static class VisualExport
{
    public const int MaxTriangles = 20_000;
    private const int MaxTextureSize = 1024;
    private const double CellStuds = 1024;

    private sealed record Look(string? Texture, string AlphaMode, double[] Color, bool Glass = false, bool DoubleSided = false, bool Glow = false);

    private sealed class Chunk(string material, Look look)
    {
        public string Material => material;
        public Look Look => look;
        public List<Vec3> Positions { get; } = [];
        public List<Vec3> Normals { get; } = [];
        public List<(double U, double V)> Uvs { get; } = [];
        public List<int> Indices { get; } = [];
        /// <summary>Where a prop mesh stands; null for map surfaces, whose positions are already final.</summary>
        public IReadOnlyList<BspProp>? Places { get; init; }
        public string? Model { get; init; }
    }

    public static VisualReport Export(
        string name, IReadOnlyList<BspFace> faces, int displacements, AssetFileSystem assets, byte[]? pakfile,
        CoordinateTransform transform, OutputDirectory output, string? replacements = null, CancellationToken cancel = default,
        IReadOnlyList<PropModel>? props = null, string? sky = null)
    {
        var textures = new Dictionary<string, VisualTexture>(StringComparer.OrdinalIgnoreCase);
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var notApplied = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var looks = new Dictionary<string, Look>(StringComparer.OrdinalIgnoreCase);
        var chunks = new List<Chunk>();
        var open = new Dictionary<(string, long, long, long), Chunk>();
        var surfaces = 0;

        foreach (var face in faces) Add(face, null);
        // Each model is built once around its own origin; its placements only move copies of it.
        foreach (var prop in props ?? [])
            foreach (var face in prop.Faces) Add(face, prop);

        void Add(BspFace face, PropModel? prop)
        {
            cancel.ThrowIfCancellationRequested();
            if (!looks.TryGetValue(face.Material, out var look))
                looks[face.Material] = look = Resolve(face);

            var points = face.Vertices.Select(transform.Point).ToList();
            var normal = CoordinateTransform.Direction(face.Normal).Normalized();
            var winding = default(Vec3);
            for (var i = 0; i < points.Count; i++) winding += points[i].Cross(points[(i + 1) % points.Count]);
            var order = Enumerable.Range(0, points.Count).ToList();
            if (winding.Dot(normal) < 0) order.Reverse();

            var triangles = new List<(int A, int B, int C)>();
            for (var i = 2; i < order.Count; i++)
                if ((points[order[i - 1]] - points[order[0]]).Cross(points[order[i]] - points[order[0]]).Length > 1e-6)
                    triangles.Add((0, i - 1, i));
            if (triangles.Count == 0) return;
            surfaces++;
            if (look.Texture != null) textures[look.Texture] = textures[look.Texture] with { Surfaces = textures[look.Texture].Surfaces + 1 };

            var center = points.Aggregate((a, b) => a + b) / points.Count;
            var key = prop is null
                ? (face.Material.ToLowerInvariant(), Cell(center.X), Cell(center.Y), Cell(center.Z))
                : ($"{prop.Name}|{props!.TakeWhile(p => p != prop).Count()}|{face.Material}", 0L, 0L, 0L);
            if (!open.TryGetValue(key, out var chunk) || chunk.Indices.Count / 3 + triangles.Count > MaxTriangles)
                chunks.Add(open[key] = chunk = new Chunk(face.Material, look) { Places = prop?.Places, Model = prop?.Name });

            // Whole repeats are dropped so tiled coordinates stay small.
            var (du, dv) = (Math.Floor(face.Uvs.Min(t => t.U)), Math.Floor(face.Uvs.Min(t => t.V)));
            var first = chunk.Positions.Count;
            foreach (var i in order)
            {
                chunk.Positions.Add(points[i]);
                chunk.Normals.Add(face.Normals is { } smooth ? CoordinateTransform.Direction(smooth[i]) : normal);
                chunk.Uvs.Add((face.Uvs[i].U - du, face.Uvs[i].V - dv));
            }
            foreach (var (a, b, c) in triangles) chunk.Indices.AddRange([first + a, first + b, first + c]);
        }

        var skybox = string.IsNullOrEmpty(sky) ? null : SkyExport.Export(sky, assets, (file, source, width, height, rgba) =>
        {
            var replacement = replacements is null ? null : Path.Combine(replacements, file["textures/".Length..]);
            var replaced = File.Exists(replacement);
            output.Write(file, replaced ? File.ReadAllBytes(replacement!) : Png.Encode(width, height, rgba));
            textures[file] = new VisualTexture(file, source, replaced, [], 0);
        }, missing);
        ExportPackedTextures();
        var meshes = WriteGltf(name, chunks, transform, output);
        var report = new VisualReport(surfaces, meshes.Sum(m => m.Triangles), displacements, meshes,
            [.. textures.Values.OrderBy(t => t.File, StringComparer.OrdinalIgnoreCase)], [.. missing], [.. notApplied], skybox);
        output.Write("visuals.json", JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true }));
        output.Write("textures.html", Encoding.UTF8.GetBytes(Gallery(report)));
        return report;

        static long Cell(double value) => (long)Math.Floor(value / CellStuds);

        Look Resolve(BspFace face)
        {
            var flat = new double[] { Unit(face.Reflectivity.X), Unit(face.Reflectivity.Y), Unit(face.Reflectivity.Z), 1 };
            try
            {
                var asset = assets.TryRead($"materials/{face.Material}.vmt") ?? throw new FileNotFoundException();
                var vmt = Vmt.Parse(Text(asset), p => assets.TryRead(p) is { } a ? Text(a) : null);
                if (vmt.IsSet("$additive")) notApplied.Add($"{face.Material}: $additive (dark areas made see-through)");
                var opacity = double.TryParse(vmt.Get("$alpha"), System.Globalization.CultureInfo.InvariantCulture, out var a0) ? Unit(a0) : 1;
                var color = Triple(vmt.Get("$color")) ?? [1, 1, 1];
                if (Triple(vmt.Get("$color2")) is { } second) color = [.. color.Select((c, i) => c * second[i])];
                if (vmt.Get("$basetexture2") != null) notApplied.Add($"{face.Material}: $basetexture2 (terrain blend; first texture only)");
                var mode = vmt.Translucent || vmt.IsSet("$additive") || opacity < 1 ? "BLEND" : vmt.AlphaTest ? "MASK" : "OPAQUE";
                // Refracting glass has no colour texture, only a distortion map and a tint.
                if (vmt.Shader.Equals("refract", StringComparison.OrdinalIgnoreCase) && vmt.Get("$basetexture") is null)
                    {
                    var tint = Triple(vmt.Get("$refracttint")) ?? [1, 1, 1];
                    return new Look(Tint(face.Material, tint), "BLEND", [.. tint, 1], Glass: true, DoubleSided: vmt.IsSet("$nocull"));
                }
                if (vmt.Get("$basetexture") is { } reference)
                {
                    var path = Vmt.TexturePath(reference);
                    if (assets.TryRead(path) is { } texture)
                    {
                        // Alpha in an opaque material is a mask for other effects, not transparency.
                        var additive = vmt.IsSet("$additive");
                        var file = TextureFile(path, additive ? ".add" : mode == "OPAQUE" ? "" : ".alpha");
                        if (!textures.TryGetValue(file, out var record))
                        {
                            var vtf = Vtf.Parse(texture.Data);
                            textures[file] = record = Save(file, path, vtf, 0, mode == "OPAQUE", additive);
                            if (vtf.Frames > 1) notApplied.Add($"{face.Material}: animation (first frame only)");
                        }
                        record.Materials.Add(face.Material);
                        return new Look(file, mode, [.. color, opacity], DoubleSided: vmt.IsSet("$nocull"),
                            // CS:S shows unlit materials at full brightness, so they glow too.
                            Glow: vmt.SelfIllum || vmt.Shader.Equals("unlitgeneric", StringComparison.OrdinalIgnoreCase));
                    }
                    missing.Add(path);
                }
                else if (vmt.IsSet("%compilewater") || vmt.Shader.Equals("water", StringComparison.OrdinalIgnoreCase)) return new Look(null, "BLEND", [.. WaterColor(Triple(vmt.Get("$fogcolor"))).Select(c => Math.Pow(c, 2.2)), 0.75], Glow: true);
                else if (Triple(vmt.Get("$color")) != null) return new Look(Tint(face.Material, color), mode, [1, 1, 1, opacity]);
                else missing.Add($"{face.Material}: no $basetexture");
            }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
            {
                missing.Add($"materials/{face.Material}.vmt");
            }
            return new Look(null, "OPAQUE", flat);
        }

        // A solid texture, because importers may ignore a material's plain colour.
        string Tint(string material, double[] rgb)
        {
            byte[] pixel = [.. rgb.Select(c => (byte)Math.Round(c * 255)), 64];
            var file = $"textures/studshift/glass_{Convert.ToHexString(pixel)}.png".ToLowerInvariant();
            if (!textures.TryGetValue(file, out var record))
            {
                output.Write(file, Png.Encode(4, 4, [.. Enumerable.Range(0, 16).SelectMany(_ => pixel)]));
                textures[file] = record = new VisualTexture(file, "glass tint", false, [], 0);
            }
            record.Materials.Add(material);
            return file;
        }

        void ExportPackedTextures()
        {
            if (pakfile is not { Length: > 0 }) return;
            var pak = new PakZip(pakfile);
            foreach (var entry in pak.Entries.Where(e => e.Path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase)))
            {
                cancel.ThrowIfCancellationRequested();
                var path = AssetFileSystem.Normalize(entry.Path);
                if (textures.Values.Any(t => t.Source.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
                try
                {
                    var vtf = Vtf.Parse(pak.Read(entry));
                    if (vtf.Faces > 1) continue; // cubemap reflections
                    for (var frame = 0; frame < vtf.Frames; frame++)
                    {
                        var file = TextureFile(path, vtf.Frames > 1 ? $".frame{frame:D3}" : "");
                        textures[file] = Save(file, path, vtf, frame, opaque: false);
                    }
                }
                catch (InvalidDataException e)
                {
                    missing.Add($"{path}: {e.Message}");
                }
            }
        }

        VisualTexture Save(string file, string source, Vtf vtf, int frame, bool opaque, bool additive = false)
        {
            var replacement = replacements is null ? null : Path.Combine(replacements, file["textures/".Length..]);
            var replaced = File.Exists(replacement);
            byte[] png;
            if (replaced) png = File.ReadAllBytes(replacement!);
            else
            {
                var mip = 0;
                while (mip < vtf.MipCount - 1 && Math.Max(vtf.Width, vtf.Height) >> mip > MaxTextureSize) mip++;
                var rgba = vtf.DecodeRgba(frame, mip: mip);
                // Roblox cannot add light, so brightness becomes opacity: black disappears.
                if (additive)
                    for (var i = 0; i < rgba.Length; i += 4)
                    {
                        var peak = Math.Max(rgba[i], Math.Max(rgba[i + 1], rgba[i + 2]));
                        for (var c = 0; c < 3; c++) rgba[i + c] = (byte)(peak == 0 ? 0 : rgba[i + c] * 255 / peak);
                        rgba[i + 3] = (byte)(peak * rgba[i + 3] / 255);
                    }
                if (opaque)
                    for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
                png = Png.Encode(Math.Max(1, vtf.Width >> mip), Math.Max(1, vtf.Height >> mip), rgba);
            }
            output.Write(file, png);
            return new VisualTexture(file, source, replaced, [], 0);
        }
    }

    /// <summary>
    /// The water's own colour, brightened as CS:S shows it (matched by eye): some grey is taken out and the
    /// strongest channel raised to 0.85. Water without a fog colour is dark blue.
    /// </summary>
    public static double[] WaterColor(double[]? fog)
    {
        if (fog is null || fog.Max() <= 0) return [0.26, 0.42, 0.53];
        var grey = fog.Min() * 0.8;
        return [.. fog.Select(c => (c - grey) * 0.85 / (fog.Max() - grey))];
    }

    // "[r g b]" from 0 to 1, or "{r g b}" from 0 to 255.
    private static double[]? Triple(string? text)
    {
        if (text is null) return null;
        var max = text.Contains('{') ? 255.0 : 1.0;
        var values = text.Trim('[', ']', '{', '}', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => double.TryParse(p, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Unit(v / max) : -1).ToArray();
        return values is [>= 0, >= 0, >= 0] ? values : null;
    }

    private static string Text(Asset asset) => Encoding.UTF8.GetString(asset.Data);

    private static double Unit(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;

    private static string TextureFile(string vtfPath, string suffix)
    {
        var path = vtfPath["materials/".Length..^".vtf".Length].ToLowerInvariant();
        var safe = path.Split('/').Select(part => new string([.. part.Select(c => c < ' ' || "<>:\"|?*".Contains(c) ? '_' : c)]));
        return $"textures/{string.Join('/', safe)}{suffix}.png";
    }

    private static string Uri(string file) => string.Join('/', file.Split('/').Select(System.Uri.EscapeDataString));

    /// <summary>
    /// CFrame components (position, then rotation rows) that put a mesh centred on <paramref name="center"/>,
    /// relative to its model's origin, where the prop stands.
    /// </summary>
    public static double[] Placement(BspProp prop, Vec3 center, CoordinateTransform transform)
    {
        // Each column is a Roblox axis taken to Source, rotated there, and brought back.
        var columns = new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(0, -1, 0) }
            .Select(axis => CoordinateTransform.Direction(PropCollision.Rotate(axis, prop.Angles))).ToArray();
        var at = transform.Point(prop.Origin) + columns[0] * center.X + columns[1] * center.Y + columns[2] * center.Z;
        return [at.X, at.Y, at.Z,
            columns[0].X, columns[1].X, columns[2].X,
            columns[0].Y, columns[1].Y, columns[2].Y,
            columns[0].Z, columns[1].Z, columns[2].Z];
    }

    private static List<VisualMesh> WriteGltf(string name, List<Chunk> chunks, CoordinateTransform transform, OutputDirectory output)
    {
        var bin = new MemoryStream();
        var writer = new BinaryWriter(bin);
        var views = new List<object>();
        var accessors = new List<object>();
        var materials = new List<object>();
        var images = new List<object>();
        var meshes = new List<object>();
        var nodes = new List<object>();
        var materialIndex = new Dictionary<(string?, string, string), int>();
        var imageIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<VisualMesh>();

        int Accessor(long start, int count, int componentType, string type, int target, double[]? min = null, double[]? max = null)
        {
            views.Add(new { buffer = 0, byteOffset = start, byteLength = bin.Position - start, target });
            var accessor = new Dictionary<string, object>
            {
                ["bufferView"] = views.Count - 1, ["componentType"] = componentType, ["count"] = count, ["type"] = type,
            };
            if (min != null) (accessor["min"], accessor["max"]) = (min, max!);
            accessors.Add(accessor);
            return accessors.Count - 1;
        }

        foreach (var chunk in chunks)
        {
            var look = chunk.Look;
            var key = (look.Texture, look.AlphaMode, string.Join(',', look.Color));
            if (!materialIndex.TryGetValue(key, out var material))
            {
                var pbr = new Dictionary<string, object> { ["baseColorFactor"] = look.Color, ["metallicFactor"] = 0, ["roughnessFactor"] = 1 };
                if (look.Texture is { } texture)
                {
                    if (!imageIndex.TryGetValue(texture, out var image))
                    {
                        imageIndex[texture] = image = images.Count;
                        images.Add(new { uri = Uri(texture) });
                    }
                    pbr["baseColorTexture"] = new { index = image };
                }
                materialIndex[key] = material = materials.Count;
                materials.Add(new { name = chunk.Material, alphaMode = look.AlphaMode, pbrMetallicRoughness = pbr });
            }

            var low = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            var high = new[] { double.MinValue, double.MinValue, double.MinValue };
            var start = bin.Position;
            // A prop mesh is stored around its own centre, which is where Roblox puts a MeshPart's position.
            var middle = default(Vec3);
            if (chunk.Places != null)
            {
                Vec3 least = chunk.Positions[0], most = chunk.Positions[0];
                foreach (var p in chunk.Positions)
                {
                    least = new Vec3(Math.Min(least.X, p.X), Math.Min(least.Y, p.Y), Math.Min(least.Z, p.Z));
                    most = new Vec3(Math.Max(most.X, p.X), Math.Max(most.Y, p.Y), Math.Max(most.Z, p.Z));
                }
                middle = (least + most) * 0.5;
            }
            foreach (var position in chunk.Positions)
            {
                var p = position - middle;
                double[] v = [(float)p.X, (float)p.Y, (float)p.Z];
                for (var i = 0; i < 3; i++)
                {
                    (low[i], high[i]) = (Math.Min(low[i], v[i]), Math.Max(high[i], v[i]));
                    writer.Write((float)v[i]);
                }
            }
            var positions = Accessor(start, chunk.Positions.Count, 5126, "VEC3", 34962, low, high);
            start = bin.Position;
            foreach (var n in chunk.Normals)
            {
                writer.Write((float)n.X);
                writer.Write((float)n.Y);
                writer.Write((float)n.Z);
            }
            var normals = Accessor(start, chunk.Normals.Count, 5126, "VEC3", 34962);
            start = bin.Position;
            foreach (var (u, v) in chunk.Uvs)
            {
                writer.Write((float)u);
                writer.Write((float)v);
            }
            var uvs = Accessor(start, chunk.Uvs.Count, 5126, "VEC2", 34962);
            start = bin.Position;
            foreach (var index in chunk.Indices) writer.Write(index);
            var indices = Accessor(start, chunk.Indices.Count, 5125, "SCALAR", 34963);

            // Plain characters only: the name travels through Roblox's importer into a Lua script.
            var leaf = new string([.. NameFilter.Clean(chunk.Material[(chunk.Material.LastIndexOf('/') + 1)..]).ToLowerInvariant()
                .Take(30).Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_')]);
            var meshName = $"{leaf}_{meshes.Count}";
            meshes.Add(new
            {
                name = meshName,
                primitives = new[] { new { attributes = new { POSITION = positions, NORMAL = normals, TEXCOORD_0 = uvs }, indices, material } },
            });
            var places = chunk.Places?.Select(p => Placement(p, middle, transform)).ToList();
            if (places is null) nodes.Add(new { name = meshName, mesh = meshes.Count - 1 });
            else
                foreach (var c in places) // glTF matrices are column by column.
                    nodes.Add(new
                    {
                        name = meshName, mesh = meshes.Count - 1,
                        matrix = new[] { c[3], c[6], c[9], 0, c[4], c[7], c[10], 0, c[5], c[8], c[11], 0, c[0], c[1], c[2], 1 },
                    });
            result.Add(new VisualMesh(meshName, chunk.Material, chunk.Indices.Count / 3,
                places is null ? [.. low.Select((v, i) => (v + high[i]) / 2)] : [middle.X, middle.Y, middle.Z],
                [.. low.Select((v, i) => high[i] - v)],
                look.Texture, look.AlphaMode,
                // Untextured colours are linear for glTF; Roblox wants display values.
                [.. look.Color.Take(3).Select(c => look.Texture is null ? Math.Pow(c, 1 / 2.2) : c)], look.Color[3], look.Glass, look.DoubleSided, places, chunk.Model, look.Glow));
        }

        if (result.Count == 0) return result;
        var gltf = new Dictionary<string, object>
        {
            ["asset"] = new { version = "2.0", generator = "Studshift" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = Enumerable.Range(0, nodes.Count).ToArray() } },
            ["nodes"] = nodes, ["meshes"] = meshes, ["materials"] = materials,
            ["buffers"] = new[] { new { uri = Uri(name + ".bin"), byteLength = bin.Length } },
            ["bufferViews"] = views, ["accessors"] = accessors,
        };
        if (images.Count > 0)
        {
            gltf["images"] = images;
            gltf["textures"] = Enumerable.Range(0, images.Count).Select(i => new { source = i }).ToArray();
        }
        output.Write(name + ".bin", bin.ToArray());
        output.Write(name + ".gltf", JsonSerializer.SerializeToUtf8Bytes(gltf));
        return result;
    }

    private static string Gallery(VisualReport report)
    {
        var html = new StringBuilder("<!doctype html><meta charset=\"utf-8\"><title>Textures</title>\n"
            + "<style>body{font:13px sans-serif;background:#222;color:#eee}figure{display:inline-block;vertical-align:top;width:260px;margin:6px}"
            + "img{width:256px;height:256px;object-fit:contain;background:#777}figcaption{word-break:break-all}</style>\n"
            + "<p>Click an image to open it full size.</p>\n");
        foreach (var t in report.Textures)
        {
            var uri = WebUtility.HtmlEncode(Uri(t.File));
            html.Append($"<figure><a href=\"{uri}\"><img loading=\"lazy\" src=\"{uri}\"></a><figcaption>{WebUtility.HtmlEncode(t.File)}<br>")
                .Append(t.Surfaces > 0 ? $"on {t.Surfaces} surfaces" : "not on a flat surface (sky, prop, decal, overlay or unused)")
                .Append(t.Replaced ? "<br><b>replaced</b>" : "").Append("</figcaption></figure>\n");
        }
        return html.ToString();
    }
}
