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
    bool DoubleSided = false, List<double[]>? Places = null, string? Model = null, bool Glow = false,
    /// <summary>The sky room it belongs to, counted from 1; 0 is the largest of the map and -1 the 3D skybox, seen from everywhere. Props have one per place.</summary>
    int Room = 0, List<int>? PlaceRooms = null, bool Water = false);

public sealed record VisualTexture(string File, string Source, bool Replaced, List<string> Materials, int Surfaces,
    /// <summary>The pictures a terrain blend was made from, so that leaving one out leaves this out too.</summary>
    List<string>? MadeFrom = null);

public sealed record VisualReport(
    int Surfaces, int Triangles, int Displacements, List<VisualMesh> Meshes,
    List<VisualTexture> Textures, List<string> Missing, List<string>? NotApplied = null, Dictionary<string, string>? Sky = null, bool Baked = false, double Shadows = 1,
    /// <summary>The tree that finds the sky room of a point (see SkyRoomTree), in studs.</summary>
    List<double[]>? RoomTree = null,
    /// <summary>For each sky room, how far down the 3D skybox goes to stay under it, in studs.</summary>
    List<double>? RoomDrops = null, int Detail = BakedLight.UsualDetail,
    /// <summary>How many steps terrain blends were made in, and whether the mixes in between share one picture.</summary>
    int BlendSteps = TextureBlend.UsualSteps, bool SharedBlend = false);

/// <summary>
/// Visual geometry as glTF with external PNG textures, in studs and Roblox axes. Nothing is uploaded.
/// Every texture packed into the map is also written out, so all of them can be reviewed first.
/// </summary>
public static class VisualExport
{
    public const int MaxTriangles = 20_000;
    private const int MaxTextureSize = 1024;
    private const double CellStuds = 1024;
    // Below the 2048 studs Roblox allows, for 3D skybox surfaces that are cut to fit.
    private const double SceneryCell = 2000;
    public const string SceneryPrefix = "sky3d_";
    private const double SceneryGap = 8;

    private sealed record Look(string? Texture, string AlphaMode, double[] Color, bool Glass = false, bool DoubleSided = false, bool Glow = false, bool Water = false, Terrain? Terrain = null);

    /// <summary>The two textures of a terrain material, and the picture that breaks up the edge between them.</summary>
    private sealed record Terrain(string First, string Second, string? Modulate);

    private sealed record Corner(Vec3 At, Vec3 Normal, double U, double V, double S, double T, Vec3 Colour, double Blend);

    // Cuts a face along the lightmap cells, so that there is a vertex wherever the light changes.
    private static IEnumerable<List<Corner>> Cut(List<Corner> face, Lightmap map, int detail)
    {
        foreach (var (s0, t0, s1, t1) in BakedLight.Cells(map, detail))
        {
            // Outer cells are left open, so nothing of the face is lost beyond the last luxel.
            var piece = face;
            if (s0 > 0) piece = Keep(piece, c => c.S - s0);
            if (s1 < map.Width - 1) piece = Keep(piece, c => s1 - c.S);
            if (t0 > 0) piece = Keep(piece, c => c.T - t0);
            if (t1 < map.Height - 1) piece = Keep(piece, c => t1 - c.T);
            if (piece.Count >= 3) yield return piece;
        }
    }

    private static List<Corner> Keep(List<Corner> polygon, Func<Corner, double> inside)
    {
        var kept = new List<Corner>();
        for (var i = 0; i < polygon.Count; i++)
        {
            var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Count]);
            var (da, db) = (inside(a), inside(b));
            if (da >= 0) kept.Add(a);
            if (da * db >= 0) continue;
            var t = da / (da - db);
            double Mix(double x, double y) => x + (y - x) * t;
            kept.Add(new Corner(a.At + (b.At - a.At) * t, a.Normal + (b.Normal - a.Normal) * t,
                Mix(a.U, b.U), Mix(a.V, b.V), Mix(a.S, b.S), Mix(a.T, b.T), a.Colour + (b.Colour - a.Colour) * t, Mix(a.Blend, b.Blend)));
        }
        return kept;
    }

    // Cuts a surface along a grid, so that no mesh is larger than Roblox allows.
    private static IEnumerable<(List<Corner> Piece, long X, long Y, long Z)> Blocks(List<Corner> face)
    {
        static long At(double v) => (long)Math.Floor(v / SceneryCell);
        for (var x = At(face.Min(c => c.At.X)); x <= At(face.Max(c => c.At.X)); x++)
            for (var y = At(face.Min(c => c.At.Y)); y <= At(face.Max(c => c.At.Y)); y++)
                for (var z = At(face.Min(c => c.At.Z)); z <= At(face.Max(c => c.At.Z)); z++)
                {
                    var (low, piece) = (new Vec3(x, y, z) * SceneryCell, face);
                    piece = Keep(Keep(piece, c => c.At.X - low.X), c => low.X + SceneryCell - c.At.X);
                    piece = Keep(Keep(piece, c => c.At.Y - low.Y), c => low.Y + SceneryCell - c.At.Y);
                    piece = Keep(Keep(piece, c => c.At.Z - low.Z), c => low.Z + SceneryCell - c.At.Z);
                    if (piece.Count >= 3) yield return (piece, x, y, z);
                }
    }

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
        public int Room { get; init; }
        /// <summary>Baked light of its surfaces, weighted by area.</summary>
        public Vec3 Light { get; set; }
        public List<Vec3> Colors { get; } = [];
    }

    public static VisualReport Export(
        string name, IReadOnlyList<BspFace> faces, int displacements, AssetFileSystem assets, byte[]? pakfile,
        CoordinateTransform transform, OutputDirectory output, IReadOnlyList<string>? replacements = null, CancellationToken cancel = default,
        IReadOnlyList<PropModel>? props = null, string? sky = null, bool baked = false, double shadows = 1,
        SkyRoomTree? rooms = null, IReadOnlyList<BspFace>? scenery = null, int detail = BakedLight.UsualDetail,
        bool geometryOnly = false, int blendSteps = TextureBlend.UsualSteps, bool sharedBlend = false)
    {
        var textures = new Dictionary<string, VisualTexture>(StringComparer.OrdinalIgnoreCase);
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var notApplied = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var looks = new Dictionary<string, Look>(StringComparer.OrdinalIgnoreCase);
        var chunks = new List<Chunk>();
        var open = new Dictionary<(string, long, long, long, int), Chunk>();
        var surfaces = 0;

        foreach (var face in faces) Add(face, null);
        foreach (var face in scenery ?? []) Add(face, null, distant: true);
        // Each model is built once around its own origin; its placements only move copies of it.
        foreach (var (prop, number) in (props ?? []).Select((p, n) => (p, n)))
            foreach (var face in prop.Faces) Add(face, prop, number: number);

        void Add(BspFace face, PropModel? prop, bool distant = false, int number = 0)
        {
            cancel.ThrowIfCancellationRequested();
            var painted = face.Paint is null ? face.Material : $"{face.Material}|{face.Paint}";
            if (!looks.TryGetValue(painted, out var look))
            {
                look = Resolve(face);
                if (face.Paint is { } paint)
                    look = look with { Color = [look.Color[0] * paint.Red, look.Color[1] * paint.Green, look.Color[2] * paint.Blue, look.Color[3] * paint.Alpha], AlphaMode = "BLEND" };
                looks[painted] = look;
            }
            // A tinted picture needs a SurfaceAppearance, which ignores vertex colours and so the baked light.
            var tinted = baked && look is { AlphaMode: "OPAQUE", Texture: not null, Glow: false, Glass: false };
            var (red, green, blue) = tinted ? (look.Color[0], look.Color[1], look.Color[2]) : (1.0, 1.0, 1.0);
            if (tinted) look = look with { Color = [1, 1, 1, look.Color[3]] };

            var points = face.Vertices.Select(transform.Point).ToList();
            var normal = CoordinateTransform.Direction(face.Normal).Normalized();
            var winding = default(Vec3);
            for (var i = 0; i < points.Count; i++) winding += points[i].Cross(points[(i + 1) % points.Count]);
            var order = Enumerable.Range(0, points.Count).ToList();
            if (winding.Dot(normal) < 0) order.Reverse();

            var lightmap = baked && !look.Glow && !look.Glass ? face.Lightmap : null;
            var corners = order.Select(i => new Corner(points[i], face.Normals is { } smooth ? CoordinateTransform.Direction(smooth[i]) : normal,
                face.Uvs[i].U, face.Uvs[i].V, lightmap?.At[i].S ?? 0, lightmap?.At[i].T ?? 0,
                look.Glow || look.Glass ? new Vec3(1, 1, 1) : face.Colors?[i] ?? new Vec3(1, 1, 1),
                look.Terrain is null ? 0 : face.Blend?[i] ?? 0)).ToList();
            var center = points.Aggregate((a, b) => a + b) / points.Count;
            // Measured just in front of the surface, so a wall belongs to the side it faces.
            var room = distant ? -1 : prop is null && rooms is not null
                ? rooms.RoomAt(face.Vertices.Aggregate((a, b) => a + b) / face.Vertices.Count + face.Normal) : 0;
            var key = prop is null
                ? (painted.ToLowerInvariant(), Cell(center.X), Cell(center.Y), Cell(center.Z), room)
                : ($"{prop.Name}|{number}|{face.Material}", 0L, 0L, 0L, 0);
            // Whole repeats are dropped so tiled coordinates stay small.
            var (du, dv) = (Math.Floor(face.Uvs.Min(t => t.U)), Math.Floor(face.Uvs.Min(t => t.V)));

            var drawn = false;
            foreach (var (part, level) in Levels(corners, blendSteps))
            {
            // The two pictures on their own stay full size and repeat; only the mixes between them are shared.
            var shared = sharedBlend && level > 0 && level < blendSteps;
            var shown = level == 0 ? look : look with { Texture = shared ? Shared(face.Material, look.Terrain!) : Step(face.Material, look.Terrain!, level) };
            var name = level == 0 ? painted.ToLowerInvariant() : $"{painted.ToLowerInvariant()}|{(shared ? "shared" : level)}";
            var tiles = shared ? Tiles(part, level, du, dv) : [part];
            var blocks = tiles.SelectMany(tile => distant ? Blocks(tile).Select(b => (b.Piece, Key: (name, b.X, b.Y, b.Z, room)))
                : [(tile, level == 0 ? key : (name, key.Item2, key.Item3, key.Item4, key.Item5))]);
            var used = false;
            foreach (var (cell, home) in blocks.SelectMany(b => lightmap is null ? [b] : Cut(b.Item1, lightmap, detail).Select(p => (p, b.Item2))))
            {
                var piece = lightmap is null ? cell : BakedLight.AlongShadow(cell, c => BakedLight.At(lightmap, c.S, c.T));
                var triangles = new List<(int A, int B, int C)>();
                for (var i = 2; i < piece.Count; i++)
                    if ((piece[i - 1].At - piece[0].At).Cross(piece[i].At - piece[0].At).Length > 1e-6)
                        triangles.Add((0, i - 1, i));
                if (triangles.Count == 0) continue;
                drawn = used = true;
                if (!open.TryGetValue(home, out var chunk) || chunk.Indices.Count / 3 + triangles.Count > MaxTriangles)
                    chunks.Add(open[home] = chunk = new Chunk(face.Material, shown) { Places = prop?.Places, Model = prop?.Name, Room = room });

                var first = chunk.Positions.Count;
                foreach (var c in piece)
                {
                    chunk.Positions.Add(c.At);
                    chunk.Normals.Add(c.Normal);
                    chunk.Uvs.Add((c.U - du, c.V - dv));
                    if (!baked) continue;
                    var light0 = lightmap is null ? c.Colour : BakedLight.At(lightmap, c.S, c.T);
                    chunk.Colors.Add(new Vec3(Math.Pow(light0.X, shadows) * red, Math.Pow(light0.Y, shadows) * green, Math.Pow(light0.Z, shadows) * blue));
                }
                foreach (var (a, b, c) in triangles) chunk.Indices.AddRange([first + a, first + b, first + c]);
                if (face.Light is { } light)
                    chunk.Light += light * triangles.Sum(t => (piece[t.B].At - piece[t.A].At).Cross(piece[t.C].At - piece[t.A].At).Length);
            }
            if (used && shown.Texture != null) textures[shown.Texture] = textures[shown.Texture] with { Surfaces = textures[shown.Texture].Surfaces + 1 };
            }
            if (drawn) surfaces++;
        }

        // The piece of a face that is nearest to each step of the blend, cut along the blend's own contour lines.
        static IEnumerable<(List<Corner> Piece, int Level)> Levels(List<Corner> face, int steps)
        {
            int Nearest(double blend) => (int)Math.Round(blend * steps);
            var (low, high) = (Nearest(face.Min(c => c.Blend)), Nearest(face.Max(c => c.Blend)));
            if (low == high)
            {
                yield return (face, low);
                yield break;
            }
            for (var level = low; level <= high; level++)
            {
                var (from, to) = ((level - 0.5) / steps, (level + 0.5) / steps);
                var piece = Keep(Keep(face, c => c.Blend - from), c => to - c.Blend);
                if (piece.Count >= 3) yield return (piece, level);
            }
        }

        // A part of a shared picture cannot repeat, so a face is cut at every repeat and each piece moved into its mix.
        IEnumerable<List<Corner>> Tiles(List<Corner> face, int level, double du, double dv)
        {
            for (var u = Math.Floor(face.Min(c => c.U) - du); u < face.Max(c => c.U) - du; u++)
                for (var v = Math.Floor(face.Min(c => c.V) - dv); v < face.Max(c => c.V) - dv; v++)
                {
                    var piece = Keep(Keep(face, c => c.U - du - u), c => u + 1 - (c.U - du));
                    piece = Keep(Keep(piece, c => c.V - dv - v), c => v + 1 - (c.V - dv));
                    if (piece.Count < 3) continue;
                    yield return [.. piece.Select(c =>
                    {
                        var (x, y) = TextureBlend.Shared(level, blendSteps, c.U - du - u, c.V - dv - v);
                        return c with { U = x + du, V = y + dv };
                    })];
                }
        }

        // The picture for one step, made when the first piece of ground needs it.
        string Step(string material, Terrain terrain, int level)
        {
            if (level == blendSteps)
            {
                if (!textures[terrain.Second].Materials.Contains(material)) textures[terrain.Second].Materials.Add(material);
                return terrain.Second;
            }
            return Made(TextureFile($"materials/{material}.vtf", $".blend{level * 100 / blendSteps}"), material, terrain, () =>
            {
                var (width, height, rgba) = Blend(terrain, level);
                return Png.Encode(width, height, rgba);
            });
        }

        // One picture with every step between the two.
        string Shared(string material, Terrain terrain) =>
            Made(TextureFile($"materials/{material}.vtf", $".blendshared{blendSteps}"), material, terrain, () => Png.Encode(
                TextureBlend.SharedSize, TextureBlend.SharedSize,
                TextureBlend.Share([.. Enumerable.Range(1, blendSteps - 1).Select(level => Blend(terrain, level))])));

        string Made(string file, string material, Terrain terrain, Func<byte[]> make)
        {
            if (!textures.TryGetValue(file, out var record))
            {
                var replacement = Replacement(file);
                if (!geometryOnly) output.Write(file, replacement != null ? File.ReadAllBytes(replacement) : make());
                textures[file] = record = new VisualTexture(file, $"blend of {terrain.First} and {terrain.Second}", replacement != null, [], 0,
                    [terrain.First, terrain.Second]);
            }
            if (!record.Materials.Contains(material)) record.Materials.Add(material);
            return file;
        }

        // Made from the pictures as they will be uploaded, so a replaced one is replaced here too.
        (int Width, int Height, byte[] Rgba) Blend(Terrain terrain, int level)
        {
            var first = Png.Decode(File.ReadAllBytes(Path.Combine(output.Root, terrain.First)));
            var second = Png.Decode(File.ReadAllBytes(Path.Combine(output.Root, terrain.Second)));
            (int, int, byte[])? modulate = null;
            if (terrain.Modulate is { } path && assets.TryRead(path) is { } asset)
            {
                var vtf = Vtf.Parse(asset.Data);
                var mip = Mip(vtf);
                modulate = (Math.Max(1, vtf.Width >> mip), Math.Max(1, vtf.Height >> mip), vtf.DecodeRgba(0, mip: mip));
            }
            var mixed = TextureBlend.Mix(first, second, (double)level / blendSteps, modulate);
            return (Math.Max(first.Width, second.Width), Math.Max(first.Height, second.Height), mixed);
        }

        static int Mip(Vtf vtf)
        {
            var mip = 0;
            while (mip < vtf.MipCount - 1 && Math.Max(vtf.Width, vtf.Height) >> mip > MaxTextureSize) mip++;
            return mip;
        }

        var skybox = string.IsNullOrEmpty(sky) ? null : SkyExport.Export(sky, assets, (file, source, width, height, rgba) =>
        {
            var replacement = Replacement(file);
            var replaced = replacement != null;
            if (!geometryOnly) output.Write(file, replaced ? File.ReadAllBytes(replacement!) : Png.Encode(width, height, rgba));
            textures[file] = new VisualTexture(file, source, replaced, [], 0);
        }, missing);
        if (!geometryOnly) ExportPackedTextures();
        var meshes = WriteGltf(name, chunks, transform, output, rooms);
        var report = new VisualReport(surfaces, meshes.Sum(m => m.Triangles), displacements, meshes,
            [.. textures.Values.OrderBy(t => t.File, StringComparer.OrdinalIgnoreCase)], [.. missing], [.. notApplied], skybox, baked, shadows,
            rooms is null ? null : [.. rooms.Nodes.Select(Plane)], rooms is null ? null : Drops(rooms.Count), detail, blendSteps, sharedBlend);
        output.Write("visuals.json", JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true }));
        if (!geometryOnly) output.Write("textures.html", Encoding.UTF8.GetBytes(Gallery(report)));
        return report;

        double[] Plane(double[] n)
        {
            var normal = new Vec3(n[0], n[1], n[2]);
            var turned = CoordinateTransform.Direction(normal).Normalized();
            return [turned.X, turned.Y, turned.Z, turned.Dot(transform.Point(normal * n[3])), n[4], n[5]];
        }

        // Seen from inside a room, only scenery within the room's own box can be in front of it, so that is what has to go under.
        List<double> Drops(int count) => [.. Enumerable.Range(0, count).Select(room =>
        {
            var points = chunks.Where(c => c.Places is null && c.Room == room).SelectMany(c => c.Positions)
                .Concat(chunks.SelectMany(c => c.Places ?? []).Where(p => rooms!.RoomAt(p.Origin) == room).Select(p => transform.Point(p.Origin)))
                .ToList();
            if (points.Count == 0) return 0;
            var (low, high) = Bounds(points);
            var top = double.MinValue;
            foreach (var chunk in chunks.Where(c => c.Room < 0 && c.Places is null))
                for (var i = 0; i + 2 < chunk.Indices.Count; i += 3)
                {
                    var (least, most) = Bounds([.. Enumerable.Range(i, 3).Select(j => chunk.Positions[chunk.Indices[j]])]);
                    if (most.X >= low.X && least.X <= high.X && most.Z >= low.Z && least.Z <= high.Z && most.Y > low.Y && least.Y < high.Y)
                        top = Math.Max(top, most.Y);
                }
            return top == double.MinValue ? 0 : Math.Floor(low.Y - SceneryGap - top);
        })];

        static (Vec3 Low, Vec3 High) Bounds(IReadOnlyList<Vec3> points)
        {
            Vec3 low = points[0], high = points[0];
            foreach (var p in points)
            {
                low = new Vec3(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z));
                high = new Vec3(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z));
            }
            return (low, high);
        }

        string? Replacement(string file) => replacements?.Select(folder => Path.Combine(folder, file["textures/".Length..])).FirstOrDefault(File.Exists);

        static long Cell(double value) => (long)Math.Floor(value / CellStuds);

        Look Resolve(BspFace face)
        {
            var flat = new double[] { Unit(face.Reflectivity.X), Unit(face.Reflectivity.Y), Unit(face.Reflectivity.Z), 1 };
            try
            {
                var asset = assets.TryRead($"materials/{face.Material}.vmt") ?? throw new FileNotFoundException();
                var vmt = Vmt.Parse(Text(asset), p => assets.TryRead(p) is { } a ? Text(a) : null);
                // Beam pictures are bright on black, and the game adds them to what is behind.
                var additive = vmt.IsSet("$additive") || vmt.Shader.Equals("sprite", StringComparison.OrdinalIgnoreCase);
                if (additive) notApplied.Add($"{face.Material}: $additive (dark areas made see-through)");
                var opacity = double.TryParse(vmt.Get("$alpha"), System.Globalization.CultureInfo.InvariantCulture, out var a0) ? Unit(a0) : 1;
                var color = Triple(vmt.Get("$color")) ?? [1, 1, 1];
                if (Triple(vmt.Get("$color2")) is { } second) color = [.. color.Select((c, i) => c * second[i])];
                var mode = vmt.Translucent || additive || opacity < 1 ? "BLEND" : vmt.AlphaTest ? "MASK" : "OPAQUE";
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
                        var file = TextureFile(path, additive ? ".add" : mode == "OPAQUE" ? "" : ".alpha");
                        if (!textures.TryGetValue(file, out var record))
                        {
                            var vtf = Vtf.Parse(texture.Data);
                            textures[file] = record = Save(file, path, vtf, 0, mode == "OPAQUE", additive);
                            if (vtf.Frames > 1) notApplied.Add($"{face.Material}: animation (first frame only)");
                        }
                        record.Materials.Add(face.Material);
                        var terrain = Second(face, vmt, file, mode);
                        return new Look(file, mode, [.. color, opacity], DoubleSided: vmt.IsSet("$nocull"),
                            // CS:S shows unlit materials at full brightness, so they glow too.
                            Glow: vmt.SelfIllum || vmt.Shader.Equals("sprite", StringComparison.OrdinalIgnoreCase) || vmt.Shader.Equals("unlitgeneric", StringComparison.OrdinalIgnoreCase), Terrain: terrain);
                    }
                    missing.Add(path);
                }
                else if (vmt.IsSet("%compilewater") || vmt.Shader.Equals("water", StringComparison.OrdinalIgnoreCase)) return new Look(null, "BLEND", [.. WaterColor(Triple(vmt.Get("$fogcolor"))).Select(c => Math.Pow(c, 2.2)), 0.35], Water: true);
                else if (Triple(vmt.Get("$color")) != null) return new Look(Tint(face.Material, color), mode, [1, 1, 1, opacity]);
                else missing.Add($"{face.Material}: no $basetexture");
            }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
            {
                missing.Add($"materials/{face.Material}.vmt");
            }
            return new Look(null, "OPAQUE", flat);
        }

        // Only opaque ground that was painted with some of the second texture needs it.
        Terrain? Second(BspFace face, Vmt vmt, string first, string mode)
        {
            if (vmt.Get("$basetexture2") is not { } reference) return null;
            var path = Vmt.TexturePath(reference);
            if (face.Blend is null) return null;
            if (mode != "OPAQUE") notApplied.Add($"{face.Material}: $basetexture2 (see-through blend; first texture only)");
            else if (assets.TryRead(path) is not { } asset) missing.Add(path);
            else
            {
                var file = TextureFile(path, "");
                if (!textures.ContainsKey(file)) textures[file] = Save(file, path, Vtf.Parse(asset.Data), 0, opaque: true);
                return new Terrain(first, file, vmt.Get("$blendmodulatetexture") is { } modulate ? Vmt.TexturePath(modulate) : null);
            }
            return null;
        }

        // A solid texture, because importers may ignore a material's plain colour.
        string Tint(string material, double[] rgb)
        {
            byte[] pixel = [.. rgb.Select(c => (byte)Math.Round(c * 255)), 64];
            var file = $"textures/studshift/glass_{Convert.ToHexString(pixel)}.png".ToLowerInvariant();
            if (!textures.TryGetValue(file, out var record))
            {
                if (!geometryOnly) output.Write(file, Png.Encode(4, 4, [.. Enumerable.Range(0, 16).SelectMany(_ => pixel)]));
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
            var replacement = Replacement(file);
            var replaced = replacement != null;
            if (geometryOnly) return new VisualTexture(file, source, replaced, [], 0);
            byte[] png;
            if (replaced) png = File.ReadAllBytes(replacement!);
            else
            {
                var mip = Mip(vtf);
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
    /// The colour of the baked light without its brightness, which Roblox supplies itself. Coarse steps let
    /// meshes share a SurfaceAppearance. Only the report carries it, so uploaded models stay the same.
    /// </summary>
    public static double[] Tint(Vec3 light)
    {
        var max = Math.Max(light.X, Math.Max(light.Y, light.Z));
        double Channel(double c) => max > 0 ? Math.Round(Math.Pow(c / max, 1 / 2.2) * 25) / 25 : 1;
        return [Channel(light.X), Channel(light.Y), Channel(light.Z)];
    }

    /// <summary>
    /// The colour water is shown in, from its fog colour. Blue water is brightened as CS:S shows it (matched by eye):
    /// some grey is taken out and the strongest channel raised to 0.85. Water of another colour, such as murky water,
    /// keeps its own and stays dark. Water without a colour is dark blue, so none turns white.
    /// </summary>
    public static double[] WaterColor(double[]? fog)
    {
        if (Plain(fog)) return [0.26, 0.42, 0.53];
        if (!Blue(fog!)) return [.. fog!.Select(c => c * MurkyBrightness / fog!.Max())];
        var grey = fog!.Min() * 0.8;
        return [.. fog!.Select(c => (c - grey) * 0.85 / (fog!.Max() - grey))];
    }

    /// <summary>The colour for Roblox terrain water, or null where the usual blue of the water script will do.</summary>
    public static double[]? TerrainWaterColor(double[]? fog) => Plain(fog) || Blue(fog!) ? null : WaterColor(fog);

    // As bright as the strongest channel of the water script's own blue.
    private const double MurkyBrightness = 118.0 / 255;

    private static bool Plain(double[]? fog) => fog is null || fog.Max() <= 0 || fog.Max() - fog.Min() < 0.15 * fog.Max();

    private static bool Blue(double[] fog) => fog[2] > fog[0] && fog[2] >= 0.9 * fog[1];

    public static double[]? FogColor(Vmt vmt) => Triple(vmt.Get("$fogcolor"));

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

    private static List<VisualMesh> WriteGltf(
        string name, List<Chunk> chunks, CoordinateTransform transform, OutputDirectory output, SkyRoomTree? rooms)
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
            var attributes = new Dictionary<string, int> { ["POSITION"] = positions, ["NORMAL"] = normals, ["TEXCOORD_0"] = uvs };
            if (chunk.Colors.Count > 0)
            {
                start = bin.Position;
                foreach (var c in chunk.Colors)
                {
                    writer.Write((float)c.X);
                    writer.Write((float)c.Y);
                    writer.Write((float)c.Z);
                }
                attributes["COLOR_0"] = Accessor(start, chunk.Colors.Count, 5126, "VEC3", 34962);
            }
            start = bin.Position;
            foreach (var index in chunk.Indices) writer.Write(index);
            var indices = Accessor(start, chunk.Indices.Count, 5125, "SCALAR", 34963);

            // Plain characters only: the name travels through Roblox's importer into a Lua script.
            var leaf = new string([.. NameFilter.Clean(chunk.Material[(chunk.Material.LastIndexOf('/') + 1)..]).ToLowerInvariant()
                .Take(30).Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_')]);
            var meshName = $"{(chunk.Room < 0 ? SceneryPrefix : "")}{leaf}_{meshes.Count}";
            meshes.Add(new
            {
                name = meshName,
                primitives = new[] { new { attributes, indices, material } },
            });
            // Glass keeps its own tint, and glowing surfaces are not lit by the map.
            var tint = chunk.Colors.Count > 0 || look.Glass || look.Glow ? [1, 1, 1] : Tint(chunk.Light);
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
                [.. look.Color.Take(3).Select((c, i) => (look.Texture is null ? Math.Pow(c, 1 / 2.2) : c) * tint[i])], look.Color[3], look.Glass, look.DoubleSided, places, chunk.Model, look.Glow,
                chunk.Room, rooms is null ? null : chunk.Places?.Select(p => rooms.RoomAt(p.Origin)).ToList(), look.Water));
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
