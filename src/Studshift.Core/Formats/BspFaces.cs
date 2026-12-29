using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>A drawn surface in Source units. UVs count texture repeats, with V pointing down.</summary>
public sealed record BspFace(
    IReadOnlyList<Vec3> Vertices, IReadOnlyList<(double U, double V)> Uvs, Vec3 Normal, string Material,
    Vec3 Reflectivity, MapEntity? Entity, IReadOnlyList<Vec3>? Normals = null, bool Solid = true,
    /// <summary>Average linear light CS:S baked onto the face, if it has a lightmap.</summary>
    Vec3? Light = null, Lightmap? Lightmap = null, IReadOnlyList<Vec3>? Colors = null,
    Paint? Paint = null,
    /// <summary>How much of the second texture each vertex of terrain shows, from 0 to 1.</summary>
    IReadOnlyList<double>? Blend = null);

/// <summary>A colour and opacity on top of the material's own.</summary>
public sealed record Paint(double Red, double Green, double Blue, double Alpha);

/// <summary>Linear light samples in rows, and where each vertex of the face falls among them.</summary>
public sealed record Lightmap(int Width, int Height, Vec3[] Samples, IReadOnlyList<(double S, double T)> At)
{
    /// <summary>The samples as display colours, kept because every cut and vertex asks for them again.</summary>
    public Vec3[]? Display { get; set; }
}

public sealed partial class Bsp
{
    private const int LumpVertexes = 3, LumpFaces = 7, LumpEdges = 12, LumpSurfEdges = 13, LumpDispVerts = 33, LumpFacesHdr = 58;
    private const int LumpLighting = 8, LumpLightingHdr = 53;

    // sky2d, sky, trigger, nodraw, hint, skip
    private const int InvisibleSurface = 0x2 | 0x4 | 0x40 | 0x80 | 0x100 | 0x200;

    // Luxels are RGB with a shared power of two. A bumped face's first set is the flat one.
    private static Lightmap? ReadLightmap(ReadOnlySpan<byte> face, ReadOnlySpan<byte> lighting, (double, double)[] at)
    {
        var (offset, count) = (Int(face, 20), (long)(Int(face, 36) + 1) * (Int(face, 40) + 1));
        if (face[16] == 255 || offset < 0 || count <= 0 || offset + count * 4 > lighting.Length) return null;
        var samples = new Vec3[count];
        for (var i = 0; i < count; i++)
        {
            var luxel = lighting.Slice(offset + i * 4, 4);
            samples[i] = new Vec3(luxel[0], luxel[1], luxel[2]) * (Math.Pow(2, (sbyte)luxel[3]) / 255);
        }
        return new Lightmap(Int(face, 36) + 1, Int(face, 40) + 1, samples, at);
    }

    /// <summary>Faces the game draws. A displacement becomes one face per triangle.</summary>
    public List<BspFace> Faces(out int displacements)
    {
        // Some maps are compiled for HDR only, and keep an ordinary face list that has no light.
        var hdr = Lump(LumpFaces).Length == 0 || Lump(LumpLighting).Length == 0 && Lump(LumpFacesHdr).Length > 0;
        var faces = Lump(hdr ? LumpFacesHdr : LumpFaces);
        var lighting = Lump(hdr ? LumpLightingHdr : LumpLighting);
        var vertexes = Lump(LumpVertexes);
        var edges = Lump(LumpEdges);
        var surfEdges = Lump(LumpSurfEdges);
        var planes = Lump(LumpPlanes);
        var texinfo = Lump(LumpTexInfo);
        var texdata = Lump(LumpTexData);
        var models = Lump(LumpModels);
        var materials = MaterialNames();
        var entities = Entities();

        // Model 0 is the world; other models are drawn where their entity places them.
        var owners = new Dictionary<int, (MapEntity?, Vec3, Vec3)> { [0] = (null, default, default) };
        foreach (var entity in entities)
            if (entity.Get("model") is ['*', .. var number] && int.TryParse(number, out var m) && m > 0 && m < models.Length / 48
                && !entity.ClassName.StartsWith("trigger", StringComparison.OrdinalIgnoreCase) && entity.Get("rendermode") != "10")
                owners[m] = (entity, ParseVector(entity.Get("origin")), ParseVector(entity.Get("angles")));

        var result = new List<BspFace>();
        displacements = 0;
        foreach (var (model, (entity, origin, angles)) in owners.OrderBy(o => o.Key))
        {
            if (model >= models.Length / 48) continue;
            var (first, count) = (Int(models, model * 48 + 40), Int(models, model * 48 + 44));
            for (var f = first; f < first + count; f++)
            {
                var face = faces.Slice(f * 56, 56);
                var info = (short)UShort(face, 10);
                if (info < 0) continue;
                var tex = texinfo.Slice(info * 72, 72);
                if ((Int(tex, 64) & InvisibleSurface) != 0) continue;
                var displacement = (short)UShort(face, 12);
                var data = texdata.Slice(Int(tex, 68) * 32, 32);
                double width = Math.Max(1, Int(data, 16)), height = Math.Max(1, Int(data, 20));

                var (start, n) = (Int(face, 4), (short)UShort(face, 8));
                var vertices = new Vec3[n];
                var uvs = new (double U, double V)[n];
                var luxels = new (double S, double T)[n];
                for (var i = 0; i < n; i++)
                {
                    var edge = Int(surfEdges, (start + i) * 4);
                    var v = UShort(edges, Math.Abs(edge) * 4 + (edge < 0 ? 2 : 0)) * 12;
                    var local = new Vec3(Float(vertexes, v), Float(vertexes, v + 4), Float(vertexes, v + 8));
                    // Alignment is relative to the model, so it is computed before placement.
                    uvs[i] = ((local.X * Float(tex, 0) + local.Y * Float(tex, 4) + local.Z * Float(tex, 8) + Float(tex, 12)) / width,
                        (local.X * Float(tex, 16) + local.Y * Float(tex, 20) + local.Z * Float(tex, 24) + Float(tex, 28)) / height);
                    luxels[i] = (local.X * Float(tex, 32) + local.Y * Float(tex, 36) + local.Z * Float(tex, 40) + Float(tex, 44) - Int(face, 28),
                        local.X * Float(tex, 48) + local.Y * Float(tex, 52) + local.Z * Float(tex, 56) + Float(tex, 60) - Int(face, 32));
                    vertices[i] = entity is null ? local : PropCollision.Rotate(local, angles) + origin;
                }
                var p = UShort(face, 0) * 20;
                var normal = new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8));
                if (entity is not null) normal = PropCollision.Rotate(normal, angles);
                var lightmap = ReadLightmap(face, lighting, luxels);
                var flat = new BspFace(vertices, uvs, normal, materials(info),
                    new Vec3(Float(data, 0), Float(data, 4), Float(data, 8)), entity,
                    Light: lightmap is null ? null : lightmap.Samples.Aggregate((a, b) => a + b) / lightmap.Samples.Length,
                    Lightmap: lightmap);
                if (displacement < 0) result.Add(flat);
                else if (n == 4)
                {
                    result.AddRange(Displace(flat, displacement));
                    displacements++;
                }
            }
        }
        return result;
    }

    // The four corners span a grid of (2^power + 1)^2 points, each pushed along its own vector.
    private List<BspFace> Displace(BspFace face, int index)
    {
        var info = Lump(LumpDispInfo).Slice(index * 176, 176);
        var verts = Lump(LumpDispVerts);
        var start = new Vec3(Float(info, 0), Float(info, 4), Float(info, 8));
        var (firstVertex, power) = (Int(info, 12), Int(info, 20));
        if (power is < 2 or > 4) throw new InvalidDataException($"Displacement {index} has power {power}.");
        // The high bit marks the field as flags; 4 turns off collision with players.
        var flags = Int(info, 24);
        var solid = flags >= 0 || (flags & 4) == 0;
        var corner = Enumerable.Range(0, 4).MinBy(i => (face.Vertices[i] - start).Length);
        var c = Enumerable.Range(0, 4).Select(i => face.Vertices[(i + corner) % 4]).ToArray();
        var t = Enumerable.Range(0, 4).Select(i => face.Uvs[(i + corner) % 4]).ToArray();

        var size = (1 << power) + 1;
        var points = new Vec3[size * size];
        var uvs = new (double U, double V)[size * size];
        var blends = new double[size * size];
        // A displacement's lightmap is a grid over its four corners, not a projection.
        var luxels = new (double S, double T)[size * size];
        for (var i = 0; i < size; i++)
            for (var j = 0; j < size; j++)
            {
                double a = (double)i / (size - 1), b = (double)j / (size - 1);
                var at = i * size + j;
                if (face.Lightmap is { } grid) luxels[at] = (b * (grid.Width - 1), a * (grid.Height - 1));
                var v = (firstVertex + at) * 20;
                var offset = new Vec3(Float(verts, v), Float(verts, v + 4), Float(verts, v + 8)) * Float(verts, v + 12);
                blends[at] = Math.Clamp(Float(verts, v + 16) / 255.0, 0, 1);
                var left = c[0] + (c[1] - c[0]) * a;
                var right = c[3] + (c[2] - c[3]) * a;
                points[at] = left + (right - left) * b + offset;
                // Texture coordinates follow the flat surface, not the displaced one.
                double u0 = t[0].U + (t[1].U - t[0].U) * a, u1 = t[3].U + (t[2].U - t[3].U) * a;
                double v0 = t[0].V + (t[1].V - t[0].V) * a, v1 = t[3].V + (t[2].V - t[3].V) * a;
                uvs[at] = (u0 + (u1 - u0) * b, v0 + (v1 - v0) * b);
            }

        // Grid steps along i then j turn the same way as the corners; flip if that faces backwards.
        var flip = (c[1] - c[0]).Cross(c[3] - c[0]).Dot(face.Normal) < 0;
        var triangles = new List<int[]>();
        for (var i = 0; i < size - 1; i++)
            for (var j = 0; j < size - 1; j++)
            {
                var at = i * size + j;
                int[][] pair = at % 2 == 1
                    ? [[at, at + size, at + 1], [at + 1, at + size, at + size + 1]]
                    : [[at, at + size, at + size + 1], [at, at + size + 1, at + 1]];
                foreach (var triangle in pair)
                {
                    if (flip) Array.Reverse(triangle);
                    triangles.Add(triangle);
                }
            }

        var smooth = new Vec3[points.Length];
        Vec3 Area(int[] x) => (points[x[1]] - points[x[0]]).Cross(points[x[2]] - points[x[0]]);
        foreach (var triangle in triangles)
            foreach (var i in triangle)
                smooth[i] += Area(triangle);

        return [.. triangles.Where(x => Area(x).Length > 1e-6).Select(x => face with
        {
            Lightmap = face.Lightmap is { } m ? m with { At = [.. x.Select(i => luxels[i])] } : null,
            Solid = solid,
            Vertices = [.. x.Select(i => points[i])],
            Uvs = [.. x.Select(i => uvs[i])],
            Blend = [.. x.Select(i => blends[i])],
            Normal = Area(x).Normalized(),
            Normals = [.. x.Select(i => smooth[i].Length > 1e-6 ? smooth[i].Normalized() : face.Normal)],
        })];
    }
}
