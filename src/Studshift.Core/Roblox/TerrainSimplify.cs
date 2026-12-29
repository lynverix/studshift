using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// Removes vertices of the terrain mesh where the ground stays within a tolerance of where it was, so that fewer parts
/// fill it. Outlines stay put, and ground steep enough to surf is only changed where it is flat already.
/// </summary>
public static class TerrainSimplify
{
    public const double UsualTolerance = 0.25;
    // For surf slopes and outlines, where a crease or a gap would be felt.
    private const double Exact = 0.02;

    private sealed class Triangle
    {
        public required int[] At;
        public required Vec3 Normal;
        public required double Side;
        public required HashSet<int> Sources;
        /// <summary>Removed vertices that this triangle now stands for.</summary>
        public List<Vec3> Covers = [];
    }

    public static bool Surfable(Vec3 normal) => Math.Abs(normal.Y) is > 0.05 and <= 0.7;

    /// <returns>The same list if the tolerance is zero.</returns>
    public static IReadOnlyList<Polygon> Simplify(IReadOnlyList<Polygon> terrain, double tolerance)
    {
        if (tolerance <= 0) return terrain;
        var ids = new Dictionary<(long, long, long), int>();
        var points = new List<Vec3>();
        int Id(Vec3 p)
        {
            var key = ((long)Math.Round(p.X * 200), (long)Math.Round(p.Y * 200), (long)Math.Round(p.Z * 200));
            if (ids.TryGetValue(key, out var id)) return id;
            points.Add(p);
            return ids[key] = points.Count - 1;
        }

        Vec3 Cross(int[] t) => (points[t[1]] - points[t[0]]).Cross(points[t[2]] - points[t[0]]);
        var triangles = terrain.Select((p, i) =>
        {
            int[] at = [.. p.Vertices.Select(Id)];
            return new Triangle { At = at, Normal = p.Normal, Side = Cross(at).Dot(p.Normal) < 0 ? -1 : 1, Sources = [i] };
        }).ToArray<Triangle?>();
        var star = points.Select(_ => new HashSet<int>()).ToArray();
        for (var i = 0; i < triangles.Length; i++)
            foreach (var v in triangles[i]!.At) star[v].Add(i);

        // Two triangles that make a rectangle are one block, which can join its neighbours. Those are left alone.
        bool InRectangle(int i) => star[triangles[i]!.At[0]].Any(j => j != i && triangles[i]!.Normal.Dot(triangles[j]!.Normal) > 1 - 1e-9
            && PartDecomposer.Surface([Polygon(i), Polygon(j)]).Count == 1);
        Polygon Polygon(int i) => new(triangles[i]!.Normal, [.. triangles[i]!.At.Select(v => points[v])]);

        bool Remove(int v)
        {
            var around = star[v].ToList();
            if (around.Count == 0) return false;
            var neighbours = around.SelectMany(i => triangles[i]!.At).Where(u => u != v).GroupBy(u => u).ToDictionary(g => g.Key, g => g.Count());
            var outline = neighbours.Where(n => n.Value == 1).Select(n => n.Key).ToList();
            if (outline.Count != 0)
            {
                // A vertex on the outline may only go if it lies on the straight line between its neighbours there.
                if (outline.Count != 2) return false;
                var line = points[outline[1]] - points[outline[0]];
                var from = points[v] - points[outline[0]];
                if (from.Dot(line) <= 0 || from.Dot(line) >= line.Dot(line) || line.Cross(from).Length > Exact * line.Length) return false;
            }
            if (neighbours.Any(n => n.Value > 2) || around.All(InRectangle)) return false;

            var surf = around.Any(i => Surfable(triangles[i]!.Normal));
            var limit = surf ? Math.Min(Exact, tolerance) : tolerance;
            var sources = around.SelectMany(i => triangles[i]!.Sources).ToHashSet();
            var covered = around.SelectMany(i => triangles[i]!.Covers).Append(points[v]).ToList();
            foreach (var u in outline.Count == 0 ? neighbours.Keys.ToList() : outline)
            {
                var gone = around.Where(i => triangles[i]!.At.Contains(u)).ToList();
                var kept = around.Except(gone).ToList();
                if (kept.Count == 0 || star[u].SelectMany(i => triangles[i]!.At).Distinct().Count(x => x != u && neighbours.ContainsKey(x)) != gone.Count)
                    continue;

                var moved = new List<(int Index, int[] At, Vec3 Normal)>();
                foreach (var i in kept)
                {
                    int[] at = [.. triangles[i]!.At.Select(x => x == v ? u : x)];
                    var cross = Cross(at);
                    if (cross.Length < 1e-4) break;
                    var normal = cross * (triangles[i]!.Side / cross.Length);
                    if (normal.Dot(triangles[i]!.Normal) < 0.7 || Surfable(normal) != Surfable(triangles[i]!.Normal)) break;
                    moved.Add((i, at, normal));
                }
                if (moved.Count != kept.Count) continue;

                var made = moved.Select(m => new Polygon(m.Normal, [.. m.At.Select(x => points[x])])).ToList();
                // Old vertices must be near the new ground, and the new ground near the old.
                var owners = covered.Select(p => made.Select((t, i) => (Far: Distance(p, t), i)).Min()).ToList();
                if (owners.Any(o => o.Far > limit)) continue;
                if (made.Any(t => Samples(t).Any(p => sources.All(s => Distance(p, terrain[s]) > limit)))) continue;

                foreach (var i in gone)
                {
                    foreach (var x in triangles[i]!.At) star[x].Remove(i);
                    triangles[i] = null;
                }
                foreach (var (i, at, normal) in moved)
                {
                    var moving = triangles[i]!;
                    (moving.At, moving.Normal, moving.Sources, moving.Covers) = (at, normal, sources, []);
                    star[u].Add(i);
                }
                for (var i = 0; i < covered.Count; i++) triangles[moved[owners[i].i].Index]!.Covers.Add(covered[i]);
                star[v].Clear();
                return true;
            }
            return false;
        }

        for (var changed = true; changed;)
        {
            changed = false;
            for (var v = 0; v < points.Count; v++) changed |= Remove(v);
        }
        return [.. Enumerable.Range(0, triangles.Length).Where(i => triangles[i] != null).Select(Polygon)];
    }

    // Middles of the sides and of the triangle.
    private static IEnumerable<Vec3> Samples(Polygon t)
    {
        var (a, b, c) = (t.Vertices[0], t.Vertices[1], t.Vertices[2]);
        return [(a + b + c) * (1.0 / 3), (a + b) * 0.5, (b + c) * 0.5, (c + a) * 0.5];
    }

    /// <summary>How far a point is from the nearest point of a triangle.</summary>
    public static double Distance(Vec3 p, Polygon triangle)
    {
        var (a, b, c) = (triangle.Vertices[0], triangle.Vertices[1], triangle.Vertices[2]);
        var normal = (b - a).Cross(c - a).Normalized();
        var height = (p - a).Dot(normal);
        var flat = p - normal * height;
        var inside = true;
        var nearest = double.MaxValue;
        foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) })
        {
            var side = to - from;
            inside &= side.Cross(flat - from).Dot(normal) >= 0;
            var t = Math.Clamp((p - from).Dot(side) / side.Dot(side), 0, 1);
            nearest = Math.Min(nearest, (p - from - side * t).Length);
        }
        return inside ? Math.Abs(height) : nearest;
    }
}
