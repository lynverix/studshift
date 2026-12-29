using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>Finds faces of solid brushes that lie wholly inside other solid brushes, so that no player can touch them.</summary>
public sealed class HiddenFaces
{
    // The face is looked at from just outside, and leftovers smaller than this cannot be touched.
    private const double Outside = 0.005, Sliver = 0.001;
    private readonly List<(MapBrush Brush, IReadOnlyList<Polygon> Faces, Vec3 Low, Vec3 High)> _solids = [];

    public void Add(MapBrush brush, IReadOnlyList<Polygon> faces)
    {
        var (low, high) = Bounds(faces.SelectMany(f => f.Vertices));
        _solids.Add((brush, faces, low, high));
    }

    public bool Hides(Polygon face, MapBrush? owner)
    {
        List<List<Vec3>> open = [[.. face.Vertices.Select(v => v + face.Normal * Outside)]];
        var (low, high) = Bounds(open[0]);
        foreach (var solid in _solids)
        {
            if (ReferenceEquals(solid.Brush, owner) || solid.Low.X > high.X || solid.High.X < low.X || solid.Low.Y > high.Y
                || solid.High.Y < low.Y || solid.Low.Z > high.Z || solid.High.Z < low.Z) continue;
            open = [.. open.SelectMany(piece => Without(piece, solid.Faces))];
            if (open.Count == 0) return true;
        }
        return false;
    }

    // What is left of a flat piece outside a convex brush.
    private static List<List<Vec3>> Without(List<Vec3> piece, IReadOnlyList<Polygon> faces)
    {
        var left = new List<List<Vec3>>();
        var within = piece;
        foreach (var f in faces)
        {
            var distance = f.Normal.Dot(f.Vertices[0]);
            var beyond = BrushBuilder.Clip(within, new Plane(-f.Normal, -distance), 1e-9);
            if (Area(beyond) > Sliver) left.Add(beyond);
            within = BrushBuilder.Clip(within, new Plane(f.Normal, distance), 1e-9);
            if (within.Count < 3) break;
        }
        // A piece that misses the brush is kept whole, not in the cuts made to find that out.
        return Area(within) > Sliver ? left : [piece];
    }

    private static double Area(IReadOnlyList<Vec3> outline)
    {
        var sum = default(Vec3);
        for (var i = 2; i < outline.Count; i++) sum += (outline[i - 1] - outline[0]).Cross(outline[i] - outline[0]);
        return sum.Length / 2;
    }

    private static (Vec3 Low, Vec3 High) Bounds(IEnumerable<Vec3> points)
    {
        var all = points.ToList();
        return (new Vec3(all.Min(p => p.X), all.Min(p => p.Y), all.Min(p => p.Z)), new Vec3(all.Max(p => p.X), all.Max(p => p.Y), all.Max(p => p.Z)));
    }
}
