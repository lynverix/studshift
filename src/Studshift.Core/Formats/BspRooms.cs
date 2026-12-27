using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>A sealed part of the map with sky walls, in Source units. The rest of the map is never seen from inside it.</summary>
public sealed record SkyRoom(Vec3 Low, Vec3 High)
{
    public bool Contains(Vec3 p) =>
        p.X >= Low.X && p.X <= High.X && p.Y >= Low.Y && p.Y <= High.Y && p.Z >= Low.Z && p.Z <= High.Z;
}

/// <summary>The small scenery around a sky_camera, which the game draws enlarged behind the map. In Source units.</summary>
public sealed record SkyScenery(Vec3 Camera, double Scale, SkyRoom Bounds, int Area)
{
    /// <summary>Where a point of the scenery appears to a player in the map.</summary>
    public Vec3 Enlarge(Vec3 p) => (p - Camera) * Scale;
}

public sealed partial class Bsp
{
    private const int LumpVisibility = 4, SkySurface = 0x2 | 0x4;
    private const double SmallestRoom = 128;

    private int LeafSize => _lumps[LumpLeafs].Version == 0 ? 56 : 32;

    public SkyScenery? Scenery()
    {
        if (Entities().FirstOrDefault(e => e.ClassName.Equals("sky_camera", StringComparison.OrdinalIgnoreCase)) is not { } camera
            || Lump(LumpNodes).Length < 32) return null;
        var (at, size) = (ParseVector(camera.Get("origin")), LeafSize);
        var leafs = Lump(LumpLeafs);
        var home = LeafAt(at) * size;
        if ((short)UShort(leafs, home + 4) < 0) return null;
        var area = UShort(leafs, home + 6) & 0x1FF;
        var (low, high) = (at, at);
        for (var l = 0; l + size <= leafs.Length; l += size)
        {
            if ((short)UShort(leafs, l + 4) < 0 || (UShort(leafs, l + 6) & 0x1FF) != area) continue;
            double Bound(ReadOnlySpan<byte> leaf, int i) => (short)UShort(leaf, 8 + i * 2);
            var leaf = leafs.Slice(l, size);
            low = new Vec3(Math.Min(low.X, Bound(leaf, 0)), Math.Min(low.Y, Bound(leaf, 1)), Math.Min(low.Z, Bound(leaf, 2)));
            high = new Vec3(Math.Max(high.X, Bound(leaf, 3)), Math.Max(high.Y, Bound(leaf, 4)), Math.Max(high.Z, Bound(leaf, 5)));
        }
        var scale = double.TryParse(camera.Get("scale"), System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 16;
        return new SkyScenery(at, scale, new SkyRoom(low, high), area);
    }

    /// <summary>True for a point of the scenery. Points inside solid ground belong to it if they are within its bounds.</summary>
    public bool IsScenery(SkyScenery scenery, Vec3 point)
    {
        if (!scenery.Bounds.Contains(point)) return false;
        var leaf = Lump(LumpLeafs).Slice(LeafAt(point) * LeafSize, 8);
        return (short)UShort(leaf, 4) < 0 || (UShort(leaf, 6) & 0x1FF) == scenery.Area;
    }

    /// <summary>
    /// The parts of an enlarged scenery surface that are not inside the space players move through. CS:S draws the scenery
    /// behind the whole map, so it never covers a stage; in Roblox it is really there, and ground would cut through one.
    /// </summary>
    public List<BspFace> OutsideMap(SkyScenery scenery, BspFace face)
    {
        var (nodes, planes, leafs, size) = (Lump(LumpNodes).ToArray(), Lump(LumpPlanes).ToArray(), Lump(LumpLeafs).ToArray(), LeafSize);
        return Keep(0, face, 0) ?? [];

        // Null when nothing is left. A surface that is kept whole is returned as it came, not in the pieces the tree cuts it into.
        List<BspFace>? Keep(int node, BspFace piece, int depth)
        {
            if (depth > nodes.Length / 32) throw new InvalidDataException("BSP model tree contains a cycle.");
            if (node < 0)
            {
                var leaf = (-1 - node) * size;
                return (short)UShort(leafs, leaf + 4) >= 0 && (UShort(leafs, leaf + 6) & 0x1FF) != scenery.Area ? null : [piece];
            }
            var p = Int(nodes, node * 32) * 20;
            var plane = new Plane(new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8)), Float(planes, p + 12));
            var (front, back) = (Half(piece, plane, 1), Half(piece, plane, -1));
            var (near, far) = (Int(nodes, node * 32 + 4), Int(nodes, node * 32 + 8));
            if (back is null) return front is null ? null : Keep(near, piece, depth + 1);
            if (front is null) return Keep(far, piece, depth + 1);
            var (a, b) = (Keep(near, front, depth + 1), Keep(far, back, depth + 1));
            if (a is [var whole] && b is [var other] && ReferenceEquals(whole, front) && ReferenceEquals(other, back)) return [piece];
            return a is null ? b : b is null ? a : [.. a, .. b];
        }

        static BspFace? Half(BspFace face, Plane plane, int sign)
        {
            const double Thin = 0.01;
            var side = face.Vertices.Select(v => plane.Side(v) * sign).ToArray();
            // A surface lying in the plane counts as in front of it.
            if (side.Max() <= Thin && !(sign > 0 && side.Min() >= -Thin)) return null;
            if (side.Min() >= -Thin) return face;
            var at = new List<(int From, int To, double T)>();
            for (var i = 0; i < side.Length; i++)
            {
                var j = (i + 1) % side.Length;
                if (side[i] >= 0) at.Add((i, i, 0));
                if (side[i] * side[j] < 0) at.Add((i, j, side[i] / (side[i] - side[j])));
            }
            if (at.Count < 3) return null;
            (double, double) Pair(IReadOnlyList<(double A, double B)> v, (int From, int To, double T) x) =>
                (v[x.From].A + (v[x.To].A - v[x.From].A) * x.T, v[x.From].B + (v[x.To].B - v[x.From].B) * x.T);
            IReadOnlyList<Vec3> Mix(IReadOnlyList<Vec3> v) => [.. at.Select(x => v[x.From] + (v[x.To] - v[x.From]) * x.T)];
            return face with
            {
                Vertices = Mix(face.Vertices), Uvs = [.. at.Select(x => Pair(face.Uvs, x))],
                Normals = face.Normals is { } normals ? Mix(normals) : null, Colors = face.Colors is { } colours ? Mix(colours) : null,
                Lightmap = face.Lightmap is { } map ? map with { At = [.. at.Select(x => Pair(map.At, x))] } : null,
            };
        }
    }

    /// <summary>
    /// Finds the sky rooms from the map's visibility data: groups of clusters that see each other and nothing else.
    /// The largest group is the map itself. Groups whose bounds reach into other parts of the map are left out, because at run
    /// time a room is only known by its bounds. Maps compiled without visibility have none.
    /// </summary>
    public List<SkyRoom> SkyRooms()
    {
        var vis = Lump(LumpVisibility);
        var leafs = Lump(LumpLeafs);
        var models = Lump(LumpModels);
        var leafSize = LeafSize;
        var camera = Scenery()?.Camera;
        if (vis.Length < 4 || models.Length < 48 || Lump(LumpNodes).Length < 32) return [];
        var count = Int(vis, 0);
        if (count <= 0 || 4 + (long)count * 8 > vis.Length) return [];

        var parent = Enumerable.Range(0, count).ToArray();
        int Group(int c)
        {
            while (parent[c] != c) c = parent[c] = parent[parent[c]];
            return c;
        }
        for (var c = 0; c < count; c++)
        {
            var at = Int(vis, 4 + c * 8);
            // A zero byte is followed by how many zero bytes it stands for.
            for (var seen = 0; seen < count && at >= 0 && at < vis.Length; at++)
            {
                if (vis[at] == 0)
                {
                    if (++at >= vis.Length || vis[at] == 0) break;
                    seen += 8 * vis[at];
                    continue;
                }
                for (var bit = 0; bit < 8 && seen + bit < count; bit++)
                    if ((vis[at] >> bit & 1) != 0) parent[Group(seen + bit)] = Group(c);
                seen += 8;
            }
        }

        var boxes = new List<(int Group, Vec3 Low, Vec3 High)>();
        for (var l = 0; l + leafSize <= leafs.Length; l += leafSize)
        {
            var cluster = (short)UShort(leafs, l + 4);
            if (cluster < 0 || cluster >= count) continue;
            var b = new double[6];
            for (var i = 0; i < 6; i++) b[i] = (short)UShort(leafs, l + 8 + i * 2);
            boxes.Add((Group(cluster), new Vec3(b[0], b[1], b[2]), new Vec3(b[3], b[4], b[5])));
        }
        var sky = new HashSet<int>();
        foreach (var point in SkySurfacePoints())
            if (Cluster(point) is >= 0 and var cluster && cluster < count) sky.Add(Group(cluster));

        var rooms = boxes.GroupBy(b => b.Group).OrderByDescending(g => g.Count()).Skip(1).Where(g => sky.Contains(g.Key))
            .Select(g => (g.Key, Room: new SkyRoom(
                new Vec3(g.Min(b => b.Low.X), g.Min(b => b.Low.Y), g.Min(b => b.Low.Z)),
                new Vec3(g.Max(b => b.High.X), g.Max(b => b.High.Y), g.Max(b => b.High.Z)))))
            .Where(r => (r.Room.High - r.Room.Low) is var size && Math.Min(size.X, Math.Min(size.Y, size.Z)) >= SmallestRoom
                && boxes.Where(b => b.Group != r.Key).Sum(b => Shared(b.Low, b.High, r.Room)) < 0.001 * size.X * size.Y * size.Z)
            .Select(r => r.Room).ToList();
        // Where two boxes overlap there is no telling which room the camera is in.
        return [.. rooms.Where(a => !(camera is { } eye && a.Contains(eye)) && rooms.All(b => ReferenceEquals(a, b) || Shared(a.Low, a.High, b) == 0))];

        static double Shared(Vec3 low, Vec3 high, SkyRoom room) =>
            Math.Max(0, Math.Min(high.X, room.High.X) - Math.Max(low.X, room.Low.X) - 2)
            * Math.Max(0, Math.Min(high.Y, room.High.Y) - Math.Max(low.Y, room.Low.Y) - 2)
            * Math.Max(0, Math.Min(high.Z, room.High.Z) - Math.Max(low.Z, room.Low.Z) - 2);
    }

    // A point just in front of each sky surface of the world.
    private List<Vec3> SkySurfacePoints()
    {
        var faces = Lump(Lump(LumpFaces).Length > 0 ? LumpFaces : LumpFacesHdr);
        var texinfo = Lump(LumpTexInfo);
        var planes = Lump(LumpPlanes);
        var vertexes = Lump(LumpVertexes);
        var edges = Lump(LumpEdges);
        var surfEdges = Lump(LumpSurfEdges);
        var models = Lump(LumpModels);
        var result = new List<Vec3>();
        var (first, count) = (Int(models, 40), Int(models, 44));
        for (var f = first; f < first + count; f++)
        {
            var face = faces.Slice(f * 56, 56);
            var (info, start, n) = ((short)UShort(face, 10), Int(face, 4), (short)UShort(face, 8));
            if (info < 0 || n <= 0 || (Int(texinfo, info * 72 + 64) & SkySurface) == 0) continue;
            var sum = default(Vec3);
            for (var i = 0; i < n; i++)
            {
                var edge = Int(surfEdges, (start + i) * 4);
                var v = UShort(edges, Math.Abs(edge) * 4 + (edge < 0 ? 2 : 0)) * 12;
                sum += new Vec3(Float(vertexes, v), Float(vertexes, v + 4), Float(vertexes, v + 8));
            }
            var p = UShort(face, 0) * 20;
            result.Add(sum / n + new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8)));
        }
        return result;
    }

    private int Cluster(Vec3 at) => (short)UShort(Lump(LumpLeafs), LeafAt(at) * LeafSize + 4);

    private int LeafAt(Vec3 at)
    {
        var nodes = Lump(LumpNodes);
        var planes = Lump(LumpPlanes);
        var node = 0;
        for (var steps = nodes.Length / 32; node >= 0; steps--)
        {
            if (steps < 0) throw new InvalidDataException("BSP model tree contains a cycle.");
            var p = Int(nodes, node * 32) * 20;
            var side = at.Dot(new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8))) - Float(planes, p + 12);
            node = Int(nodes, node * 32 + (side >= 0 ? 4 : 8));
        }
        return -1 - node;
    }
}
