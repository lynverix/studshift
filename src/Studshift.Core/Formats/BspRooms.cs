using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>A box in Source units.</summary>
public sealed record SkyRoom(Vec3 Low, Vec3 High)
{
    public bool Contains(Vec3 p) =>
        p.X >= Low.X && p.X <= High.X && p.Y >= Low.Y && p.Y <= High.Y && p.Z >= Low.Z && p.Z <= High.Z;
}

/// <summary>
/// The sealed parts of a map, numbered from 0 (the largest): nothing in one is ever seen from another. They are found by walking
/// a tree of planes. A node is {x, y, z, distance, front, back}; a child of 0 or more is a node, and -1 - room ends the walk.
/// The last node is the root. In Source units.
/// </summary>
public sealed record SkyRoomTree(IReadOnlyList<double[]> Nodes, int Count)
{
    public int RoomAt(Vec3 p)
    {
        var n = Nodes.Count - 1;
        while (n >= 0)
        {
            var t = Nodes[n];
            n = (int)t[p.X * t[0] + p.Y * t[1] + p.Z * t[2] >= t[3] ? 4 : 5];
        }
        return -1 - n;
    }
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
                Blend = face.Blend is { } blend ? [.. at.Select(x => blend[x.From] + (blend[x.To] - blend[x.From]) * x.T)] : null,
                Lightmap = face.Lightmap is { } map ? map with { At = [.. at.Select(x => Pair(map.At, x))] } : null,
            };
        }
    }

    /// <summary>
    /// Finds the sky rooms from the map's visibility data: groups of clusters that see each other and nothing else. Each one is
    /// found by the map's own tree, so their bounds may overlap. Null for a map that is one piece, has no sky surfaces or was
    /// compiled without visibility.
    /// </summary>
    public SkyRoomTree? SkyRooms()
    {
        var vis = Lump(LumpVisibility).ToArray();
        var leafs = Lump(LumpLeafs).ToArray();
        var nodes = Lump(LumpNodes).ToArray();
        var planes = Lump(LumpPlanes).ToArray();
        var leafSize = LeafSize;
        var area = Scenery()?.Area;
        if (vis.Length < 4 || Lump(LumpModels).Length < 48 || nodes.Length < 32) return null;
        var count = Int(vis, 0);
        if (count <= 0 || 4 + (long)count * 8 > vis.Length) return null;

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

        // The group of a leaf players can be in, or -1 for solid, outside the map and the 3D skybox.
        int GroupOf(int leaf)
        {
            var at = leaf * leafSize;
            var cluster = (short)UShort(leafs, at + 4);
            return cluster < 0 || cluster >= count || (UShort(leafs, at + 6) & 0x1FF) == area ? -1 : Group(cluster);
        }
        var found = Enumerable.Range(0, leafs.Length / leafSize).Where(l => GroupOf(l) >= 0).GroupBy(GroupOf)
            .Where(g =>
            {
                double Size(int i) => g.Max(l => (short)UShort(leafs, l * leafSize + 14 + i * 2))
                    - g.Min(l => (short)UShort(leafs, l * leafSize + 8 + i * 2));
                return Math.Min(Size(0), Math.Min(Size(1), Size(2))) >= SmallestRoom;
            })
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        var rooms = found.Select((group, room) => (group, room)).ToDictionary(r => r.group, r => r.room);
        if (rooms.Count < 2 || !SkySurfacePoints().Any(p => GroupOf(LeafAt(p)) is var g && rooms.ContainsKey(g))) return null;

        const int Any = int.MinValue;
        var tree = new List<double[]>();
        var root = Build(0, 0);
        return root < 0 ? null : new SkyRoomTree(tree, rooms.Count);

        // Branches that lead to only one room are left out. Where no room is, either answer will do.
        int Build(int node, int depth)
        {
            if (depth > nodes.Length / 32) throw new InvalidDataException("BSP model tree contains a cycle.");
            if (node < 0) return rooms.TryGetValue(GroupOf(-1 - node), out var room) ? -1 - room : Any;
            var front = Build(Int(nodes, node * 32 + 4), depth + 1);
            var back = Build(Int(nodes, node * 32 + 8), depth + 1);
            if (front == Any) return back;
            if (back == Any || (front < 0 && front == back)) return front;
            var p = Int(nodes, node * 32) * 20;
            tree.Add([Float(planes, p), Float(planes, p + 4), Float(planes, p + 8), Float(planes, p + 12), front, back]);
            return tree.Count - 1;
        }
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
