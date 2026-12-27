using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>One model with one skin: its surfaces around its own origin, and everywhere it stands.</summary>
public sealed record PropModel(string Name, IReadOnlyList<BspFace> Faces, IReadOnlyList<BspProp> Places)
{
    /// <summary>Every copy as surfaces where it stands in the map.</summary>
    public IEnumerable<BspFace> Placed() => Places.SelectMany(p => Faces.Select(f => f with
    {
        Vertices = [.. f.Vertices.Select(v => PropCollision.Rotate(v, p.Angles) + p.Origin)],
        Normal = PropCollision.Rotate(f.Normal, p.Angles),
        Normals = f.Normals is { } normals ? [.. normals.Select(n => PropCollision.Rotate(n, p.Angles))] : null,
    }));
}

public static class PropVisuals
{
    public static List<PropModel> Load(IReadOnlyList<BspProp> props, AssetFileSystem assets, ICollection<string> missing, bool baked = false, BspLight? ambient = null)
    {
        var result = new List<PropModel>();
        foreach (var group in props.GroupBy(p => (Model: p.Model.Replace('\\', '/').ToLowerInvariant(), p.Skin))
                     .OrderBy(g => g.Key.Model, StringComparer.Ordinal).ThenBy(g => g.Key.Skin))
        {
            var (path, skin) = group.Key;
            try
            {
                var model = Mdl.Parse(Read(path), Read(Path.ChangeExtension(path, ".vvd")), Read(Path.ChangeExtension(path, ".dx90.vtx")));
                var places = group.ToList();
                var lit = baked ? places.Select(p => Lighting(model, p.Lighting) ?? Ambient(model, p)).ToList() : [];
                if (lit.All(l => l is null))
                {
                    result.Add(new PropModel(path, Faces(model, skin, null), places));
                    continue;
                }
                // Copies share a mesh, and so its light, when they stand in much the same light.
                var triangles = Math.Max(1, model.Meshes.Sum(m => m.Indices.Count / 3));
                foreach (var alike in places.Count <= 3 ? Alike(lit, 0, 3) : Alike(lit, SameLight, Math.Clamp(MostExtraTriangles / triangles, 2, MostGroups)))
                    result.Add(new PropModel(path, Faces(model, skin, Average([.. alike.Select(n => lit[n]).OfType<Vec3[][]>()])), [.. alike.Select(n => places[n])]));
            }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
            {
                missing.Add($"{path} ({group.Count()} props): {e.Message}");
            }
        }
        return result;

        List<BspFace> Faces(Mdl model, int skin, Vec3[][]? light)
        {
                var faces = new List<BspFace>();
                foreach (var (mesh, number) in model.Meshes.Select((m, n) => (m, n)))
                {
                    var candidates = model.Materials(mesh.Material, skin).ToList();
                    var material = candidates.FirstOrDefault(m => assets.TryRead($"materials/{m}.vmt") != null)
                        ?? candidates.FirstOrDefault() ?? "missing";
                    for (var i = 0; i < mesh.Indices.Count; i += 3)
                    {
                        var v = new[] { model.Vertices[mesh.Indices[i]], model.Vertices[mesh.Indices[i + 1]], model.Vertices[mesh.Indices[i + 2]] };
                        // Clockwise from the front, so the front is along this cross product.
                        var normal = (v[2].Position - v[0].Position).Cross(v[1].Position - v[0].Position);
                        if (normal.Length <= 1e-9) continue;
                        faces.Add(new BspFace([.. v.Select(x => x.Position)], [.. v.Select(x => (x.U, x.V))],
                            normal.Normalized(), material, new Vec3(0.5, 0.5, 0.5), null, [.. v.Select(x => x.Normal)],
                            Colors: light is null ? null : [.. Enumerable.Range(i, 3).Select(k => light[number][mesh.Hardware[k]])]));
                    }
                }
                return faces;
        }

        // CS:S's own light for one placed prop, per mesh and hardware vertex. Null if absent or not matching.
        Vec3[][]? Lighting(Mdl model, int prop)
        {
            var file = prop < 0 ? null : assets.TryRead($"sp_{prop}.vhv") ?? assets.TryRead($"sp_hdr_{prop}.vhv");
            return file is null ? null : ReadLighting(file.Data, [.. model.Meshes.Select(m => m.HardwareCount)]);
        }

        // What CS:S does for a model without a light file, worked out for each vertex.
        Vec3[][]? Ambient(Mdl model, BspProp place)
        {
            if (ambient?.At(place.LitFrom ?? PropCollision.Rotate(model.LitFrom, place.Angles) + place.Origin) is not { } light) return null;
            var turned = model.Vertices.Select(v => BakedLight.Shown(light(v.Normal.Length > 1e-6 ? PropCollision.Rotate(v.Normal, place.Angles).Normalized() : new Vec3(0, 0, 1)))).ToArray();
            return [.. model.Meshes.Select(mesh =>
            {
                var colours = new Vec3[mesh.HardwareCount];
                for (var i = 0; i < mesh.Indices.Count; i++) colours[mesh.Hardware[i]] = turned[mesh.Indices[i]];
                return colours;
            })];
        }

        static Vec3[][]? Average(List<Vec3[][]> all) => all.Count == 0 ? null
            : [.. all[0].Select((mesh, m) => mesh.Select((_, v) => all.Aggregate(default(Vec3), (sum, one) => sum + one[m][v]) / all.Count).ToArray())];

        byte[] Read(string file) => assets.TryRead(file)?.Data ?? throw new FileNotFoundException($"{file} not found.");
    }

    private const double SameLight = 0.15;
    private const int MostGroups = 8, MostExtraTriangles = 40_000;

    /// <summary>
    /// Sorts copies by their light: each joins the first group it differs from by no more than <paramref name="tolerance"/>
    /// on average, or starts one. Copies without light join the first group. Past <paramref name="most"/> groups they join the nearest.
    /// </summary>
    public static List<List<int>> Alike(IReadOnlyList<Vec3[][]?> lit, double tolerance, int most)
    {
        var groups = new List<(Vec3[][] Light, List<int> Copies)>();
        var dark = new List<int>();
        for (var n = 0; n < lit.Count; n++)
        {
            if (lit[n] is not { } light) { dark.Add(n); continue; }
            var (nearest, least) = (-1, double.MaxValue);
            for (var g = 0; g < groups.Count && least > tolerance; g++)
                if (Difference(groups[g].Light, light) is var d && d < least) (nearest, least) = (g, d);
            if (nearest >= 0 && (least <= tolerance || groups.Count >= most)) groups[nearest].Copies.Add(n);
            else groups.Add((light, [n]));
        }
        if (groups.Count == 0) return [dark];
        groups[0].Copies.AddRange(dark);
        return [.. groups.Select(g => g.Copies)];

        static double Difference(Vec3[][] a, Vec3[][] b)
        {
            var (sum, count) = (0.0, 0);
            for (var m = 0; m < a.Length; m++)
                for (var v = 0; v < a[m].Length; v++, count++) sum += (a[m][v] - b[m][v]).Length;
            return count == 0 ? 0 : sum / count;
        }
    }

    /// <summary>Reads a .vhv file: BGRA per vertex at half brightness, three of them on bump mapped props.</summary>
    public static Vec3[][]? ReadLighting(byte[] data, int[] counts)
    {
        int Int(int at) => BitConverter.ToInt32(data, at);
        if (data.Length < 40) return null;
        var (size, headers) = (Int(12), Int(20));
        if (size < 4 || size % 4 != 0 || headers < 0 || 40 + (long)headers * 28 > data.Length) return null;
        var detailed = Enumerable.Range(0, headers).Select(h => 40 + h * 28)
            .Where(h => Int(h) == 0 && Int(h + 4) > 0).Select(h => (Count: Int(h + 4), Offset: Int(h + 8))).ToList();
        var result = new Vec3[counts.Length][];
        var next = 0;
        for (var m = 0; m < counts.Length; m++)
        {
            result[m] = new Vec3[counts[m]];
            if (counts[m] == 0) continue;
            if (next == detailed.Count) return null;
            var (count, offset) = detailed[next++];
            if (count != counts[m] || offset < 0 || offset + (long)count * size > data.Length) return null;
            for (var v = 0; v < count; v++)
            {
                var sum = default(Vec3);
                for (var at = offset + v * size; at < offset + (v + 1) * size; at += 4) sum += new Vec3(data[at + 2], data[at + 1], data[at]);
                var colour = sum / (size / 4) * (2.0 / 255);
                result[m][v] = new Vec3(BakedLight.Lift(colour.X), BakedLight.Lift(colour.Y), BakedLight.Lift(colour.Z));
            }
        }
        return result;
    }
}
