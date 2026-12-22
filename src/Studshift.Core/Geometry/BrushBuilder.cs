namespace Studshift.Core.Geometry;

public sealed record Polygon(Vec3 Normal, IReadOnlyList<Vec3> Vertices);

public static class BrushBuilder
{
    private const double HalfExtent = 131072;
    private const double PlaneEpsilon = 0.001;
    private const double WeldDistance = 0.01;

    /// <summary>Face polygons of a convex brush, or null when the planes do not enclose a volume.</summary>
    public static List<Polygon>? Build(IReadOnlyList<Plane> planes)
    {
        var unique = new List<Plane>();
        foreach (var p in planes)
            if (!unique.Any(u => u.Normal.Dot(p.Normal) > 1 - 1e-9 && Math.Abs(u.Distance - p.Distance) < PlaneEpsilon))
                unique.Add(p);

        var faces = new List<Polygon>();
        for (var i = 0; i < unique.Count; i++)
        {
            var winding = BaseWinding(unique[i]);
            for (var j = 0; j < unique.Count && winding.Count >= 3; j++)
                if (i != j) winding = Clip(winding, unique[j]);
            Clean(winding);
            if (winding.Count >= 3) faces.Add(new Polygon(unique[i].Normal, winding));
        }
        if (faces.Count < 4 || faces.Any(f => f.Vertices.Any(v => Math.Abs(v.X) >= HalfExtent / 2
                || Math.Abs(v.Y) >= HalfExtent / 2 || Math.Abs(v.Z) >= HalfExtent / 2)))
            return null;
        return faces;
    }

    private static List<Vec3> BaseWinding(Plane plane)
    {
        var n = plane.Normal;
        var helper = Math.Abs(n.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
        var u = helper.Cross(n).Normalized() * HalfExtent;
        var v = n.Cross(u);
        var origin = n * plane.Distance;
        return [origin - u - v, origin + u - v, origin + u + v, origin - u + v];
    }

    // Keeps the part behind the plane (inside the solid).
    internal static List<Vec3> Clip(List<Vec3> winding, Plane plane, double epsilon = PlaneEpsilon)
    {
        var result = new List<Vec3>(winding.Count + 1);
        for (var i = 0; i < winding.Count; i++)
        {
            var a = winding[i];
            var b = winding[(i + 1) % winding.Count];
            double da = plane.Side(a), db = plane.Side(b);
            if (da <= epsilon) result.Add(a);
            if ((da > epsilon && db < -epsilon) || (da < -epsilon && db > epsilon))
                result.Add(a + (b - a) * (da / (da - db)));
        }
        return result;
    }

    private static void Clean(List<Vec3> w)
    {
        for (var i = w.Count - 1; i >= 0 && w.Count >= 3; i--)
            if ((w[i] - w[(i + 1) % w.Count]).Length < WeldDistance) w.RemoveAt(i);
        for (var i = w.Count - 1; i >= 0 && w.Count >= 3; i--)
        {
            var a = w[(i + w.Count - 1) % w.Count];
            var edge = w[(i + 1) % w.Count] - a;
            if (edge.Cross(w[i] - a).Length / Math.Max(edge.Length, 1e-12) < PlaneEpsilon) w.RemoveAt(i);
        }
    }
}
