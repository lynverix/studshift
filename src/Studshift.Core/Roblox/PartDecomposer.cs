using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

public enum PartKind { Block, Wedge, CornerWedge, Cylinder }

/// <summary>A Part, WedgePart, CornerWedgePart or cylinder Part (its length along X) in studs. X, Y, Z are the CFrame's unit axes.</summary>
public sealed record RobloxPart(PartKind Kind, Vec3 Size, Vec3 Position, Vec3 X, Vec3 Y, Vec3 Z)
{
    /// <summary>Points round both ends of a cylinder. Its <see cref="Corners"/> are those of the box round it.</summary>
    public IEnumerable<Vec3> Rim() =>
        from end in new[] { -0.5, 0.5 }
        from step in Enumerable.Range(0, 24)
        let angle = step * Math.PI / 12
        select Position + X * (Size.X * end) + Y * (Math.Cos(angle) * Size.Y / 2) + Z * (Math.Sin(angle) * Size.Z / 2);

    public IEnumerable<Vec3> Corners()
    {
        foreach (var sx in new[] { -0.5, 0.5 })
            foreach (var sy in new[] { -0.5, 0.5 })
                foreach (var sz in new[] { -0.5, 0.5 })
                    // A wedge has no top-front edge; a corner wedge's only top vertex is at +X, -Z.
                    if (Kind is PartKind.Block or PartKind.Cylinder || sy < 0 || (Kind == PartKind.Wedge ? sz > 0 : sx > 0 && sz < 0))
                        yield return Position + X * (Size.X * sx) + Y * (Size.Y * sy) + Z * (Size.Z * sz);
    }
}

public enum Decomposition { Box, Wedge, Prism, Mitred, Shell, Cylinder }

public static class PartDecomposer
{
    public const double ShellThickness = 0.01;
    private const double MinSize = 0.001;
    private const double AngleTolerance = 1e-5;
    private const double LengthTolerance = 1e-4;
    // Decompiled brushes are rounded to a hundredth of a unit, which leaves square faces very slightly out of square.
    private const double RoundedAngle = 2e-3, RoundedLength = 0.01;
    // How far the side of a cylinder may be from the many-sided pillar it stands for, in studs.
    private const double CylinderError = 0.15;

    public static (Decomposition Kind, List<RobloxPart> Parts) Decompose(IReadOnlyList<Polygon> faces)
    {
        var best = Filled(faces, AngleTolerance)
            ?? (TryMitred(faces) is { } mitred ? (Decomposition.Mitred, mitred) : (Decomposition.Shell, Shell(faces)));
        // A rounded brush can fail the exact tests and end up in many more parts than its shape needs.
        return best.Parts.Count > 1 && Filled(faces, RoundedAngle) is { } close && close.Parts.Count < best.Parts.Count ? close : best;
    }

    // A brush that can be filled solid: a box, or a right prism (two parallel end caps, all other faces perpendicular
    // to them). With more than the exact slack, only parts that stay true to the brush count.
    private static (Decomposition Kind, List<RobloxPart> Parts)? Filled(IReadOnlyList<Polygon> faces, double slack)
    {
        var rounded = slack > AngleTolerance;
        var opposite = -1 + Math.Max(1e-9, slack * slack);
        if (TryBox(faces, slack) is { } box && (!rounded || Fits(faces, [box]))) return (Decomposition.Box, [box]);

        (Decomposition, List<RobloxPart>)? best = null;
        var vertices = faces.SelectMany(f => f.Vertices).ToList();
        foreach (var end in faces.Where(f => f.Vertices.Count + 2 == faces.Count).OrderBy(f => f.Vertices.Count))
        {
            var u = end.Normal;
            if (!faces.Any(o => o.Normal.Dot(u) < opposite && o.Vertices.Count == end.Vertices.Count)
                || faces.Count(f => Math.Abs(f.Normal.Dot(u)) < slack) != end.Vertices.Count)
                continue;
            var depth = end.Vertices[0].Dot(u) - vertices.Min(v => v.Dot(u));
            if (Cylinder(end.Vertices, u, depth) is { } pillar) return (Decomposition.Cylinder, [pillar]);
            var parts = new List<RobloxPart>();
            // A cut that ends on a side splits that side in two, so ramps and floors are cut last.
            AddFace(parts, end.Vertices, u, depth, (a, b) => faces.Any(f => Ridden(f)
                && Math.Abs(f.Normal.Dot(a - f.Vertices[0])) < LengthTolerance && Math.Abs(f.Normal.Dot(b - f.Vertices[0])) < LengthTolerance), slack);
            if (Strips(end.Vertices, u, depth, slack) is { } strips && strips.Count < parts.Count) parts = strips;
            if (rounded && !Fits(faces, parts)) continue;
            if (best is null || parts.Count < best.Value.Item2.Count) best = (parts.Count == 1 ? Decomposition.Wedge : Decomposition.Prism, parts);
            if (!rounded) break;
        }
        return best;
    }

    // An upright pillar with many equal sides. Lying ones are left as they are, because players surf along their sides.
    private static RobloxPart? Cylinder(IReadOnlyList<Vec3> outline, Vec3 normal, double depth)
    {
        if (outline.Count < 12 || Math.Abs(normal.Y) < 0.999) return null;
        var centre = outline.Aggregate((a, b) => a + b) / outline.Count;
        var corners = outline.Select(v => (v - centre).Length).ToList();
        var sides = outline.Select((v, i) => ((v + outline[(i + 1) % outline.Count]) / 2 - centre).Length).ToList();
        var (outer, inner) = (corners.Max(), sides.Min());
        if ((outer - inner) / 2 > CylinderError || outer - corners.Min() > CylinderError || sides.Max() - inner > CylinderError) return null;
        var (x, y) = (normal.Normalized(), (outline[0] - centre).Normalized());
        return new RobloxPart(PartKind.Cylinder, new Vec3(depth, outer + inner, outer + inner), centre - x * (depth / 2), x, y, x.Cross(y));
    }

    // An outline whose opposite edges form rectangles, such as a regular polygon (pipes and pillars), is exactly covered
    // by one block for each pair of edges, all crossing in the middle. Every outer face stays one part.
    private static List<RobloxPart>? Strips(IReadOnlyList<Vec3> outline, Vec3 normal, double depth, double slack)
    {
        var (count, half) = (outline.Count, outline.Count / 2);
        if (count < 6 || count % 2 != 0) return null;
        var centre = outline.Aggregate((a, b) => a + b) / count;
        var parts = new List<RobloxPart>();
        for (var i = 0; i < half; i++)
        {
            if (((outline[i] + outline[i + half]) / 2 - centre).Length > RoundedLength
                || Rectangle(new Polygon(normal, [outline[i], outline[i + 1], outline[i + half], outline[(i + half + 1) % count]]), depth, slack) is not { } block)
                return null;
            parts.Add(block);
        }
        return parts;
    }

    // Whether the parts stay inside the brush and reach all of its corners.
    private static bool Fits(IReadOnlyList<Polygon> faces, List<RobloxPart> parts) =>
        Protrusion(faces, parts) <= RoundedLength && faces.SelectMany(f => f.Vertices).All(v => parts.Any(p =>
        {
            var d = v - p.Position;
            double x = d.Dot(p.X), y = d.Dot(p.Y), z = d.Dot(p.Z);
            return Math.Abs(x) <= p.Size.X / 2 + RoundedLength && Math.Abs(y) <= p.Size.Y / 2 + RoundedLength
                && Math.Abs(z) <= p.Size.Z / 2 + RoundedLength
                && (p.Kind != PartKind.Wedge || y / p.Size.Y <= z / p.Size.Z + RoundedLength / Math.Min(p.Size.Y, p.Size.Z));
        }));

    /// <summary>
    /// Thin slabs behind every face. No slab reaches outside the brush: next to an edge sharper than
    /// 90 degrees the face is inset by up to thickness × cot(angle), leaving a tiny chamfer.
    /// Beside a ramp or floor the other slabs also stop short of its surface, because an edge that is level
    /// with it is one more seam to catch on.
    /// </summary>
    public static List<RobloxPart> Shell(IReadOnlyList<Polygon> faces, IReadOnlySet<Polygon>? hidden = null)
    {
        var parts = new List<RobloxPart>();
        var vertices = faces.SelectMany(f => f.Vertices).ToList();
        foreach (var face in faces.Where(f => hidden?.Contains(f) != true))
        {
            var depth = face.Vertices[0].Dot(face.Normal) - vertices.Min(v => v.Dot(face.Normal));
            var thickness = Math.Min(ShellThickness, depth);
            var outline = face.Vertices.ToList();
            foreach (var other in faces)
            {
                var shift = thickness * Math.Min(0, face.Normal.Dot(other.Normal));
                if (Ridden(other) && !Ridden(face)) shift = Math.Min(shift, -ShellThickness / 2);
                if (other != face && shift < 0 && outline.Count >= 3)
                    outline = BrushBuilder.Clip(outline, new Plane(other.Normal, other.Normal.Dot(other.Vertices[0]) + shift), 1e-9);
            }
            if (outline.Count >= 3) AddFace(parts, outline, face.Normal, thickness);
        }
        return parts;
    }

    // Players slide or stand on these, so every seam in them counts.
    private static bool Ridden(Polygon face) => face.Normal.Y > 0.05;

    // Fills a flat outline reaching `thickness` behind it, with as few seams as possible.
    private static void AddFace(List<RobloxPart> parts, IReadOnlyList<Vec3> outline, Vec3 normal, double thickness, Func<Vec3, Vec3, bool>? keep = null, double slack = AngleTolerance)
    {
        if (Rectangle(new Polygon(normal, outline), thickness, slack) is { } whole)
        {
            parts.Add(whole);
            return;
        }
        if (outline.Count == 4 && Trapezoid(outline, normal, thickness, keep) is { } pieces)
        {
            parts.AddRange(pieces);
            return;
        }
        for (var i = 1; i + 1 < outline.Count; i++)
            AddSlab(parts, outline[0], outline[i], outline[i + 1], normal, thickness, keep);
    }

    // The ends of a curved ramp are cut at an angle: one block for the middle and one wedge for each slanted end,
    // so the seams run across the ramp near its ends instead of diagonally along all of it.
    private static List<RobloxPart>? Trapezoid(IReadOnlyList<Vec3> v, Vec3 normal, double thickness, Func<Vec3, Vec3, bool>? keep)
    {
        List<RobloxPart>? best = null;
        var most = 0.0;
        for (var i = 0; i < 2; i++)
        {
            Vec3 a = v[i], b = v[i + 1], c = v[i + 2], d = v[(i + 3) % 4];
            var along = (b - a).Normalized();
            if (along.Cross((c - d).Normalized()).Length > AngleTolerance) continue;
            var up = normal.Cross(along).Normalized();
            if (up.Dot(d - a) < 0) up = -up;
            double At(Vec3 p) => (p - a).Dot(along);
            double from = Math.Max(0, At(d)), to = Math.Min(At(b), At(c)), height = (d - a).Dot(up);
            if (to - from < MinSize || height < MinSize || to - from <= most) continue;
            // Both long sides are cut wherever an end leans, and one of them may belong to a ramp.
            if (keep != null && (keep(a, b) && (from > MinSize || At(b) - to > MinSize) || keep(d, c) && (from - At(d) > MinSize || At(c) - to > MinSize))) continue;
            var made = new List<RobloxPart>();
            Vec3 Low(double x) => a + along * x;
            Vec3 High(double x) => a + along * x + up * height;
            made.Add(Rectangle(new Polygon(normal, [Low(from), Low(to), High(to), High(from)]), thickness)!);
            AddCorner(from, At(d), 0);
            AddCorner(to, At(c), At(b));
            (best, most) = (made, to - from);

            // The right angle is where the block ends, on whichever side reaches further.
            void AddCorner(double block, double high, double low)
            {
                if (Math.Abs(high - block) >= MinSize) AddWedge(made, High(block), High(high), Low(block), normal, thickness);
                else if (Math.Abs(low - block) >= MinSize) AddWedge(made, Low(block), Low(low), High(block), normal, thickness);
            }
        }
        return best;
    }

    // A triangular prism with a right-angled cross-section and slanted ends (a mitred surf ramp):
    // a straight middle plus, at each slanted end, a pyramid that is exactly a CornerWedge.
    private static List<RobloxPart>? TryMitred(IReadOnlyList<Polygon> faces)
    {
        if (faces.Count != 5) return null;
        var ends = faces.Where(f => f.Vertices.Count == 3).ToList();
        foreach (var (first, second) in from a in ends from b in ends where a != b select (a, b))
        {
            var sides = faces.Where(f => f != first && f != second).ToList();
            var axis = sides[0].Normal.Cross(sides[1].Normal);
            if (axis.Length < AngleTolerance) continue;
            axis = axis.Normalized();
            if (Math.Abs(sides[2].Normal.Dot(axis)) > AngleTolerance) continue;

            // Group vertices by where they land on the cross-section plane.
            var columns = faces.SelectMany(f => f.Vertices)
                .GroupBy(v => { var p = v - axis * v.Dot(axis); return (Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(p.Z, 3)); })
                .Select(g => (At: g.First() - axis * g.First().Dot(axis), Min: g.Min(v => v.Dot(axis)), Max: g.Max(v => v.Dot(axis))))
                .ToList();
            if (columns.Count != 3) return null;
            var right = columns.FindIndex(c =>
            {
                var others = columns.Where(o => o != c).Select(o => (o.At - c.At).Normalized()).ToList();
                return Math.Abs(others[0].Dot(others[1])) < AngleTolerance;
            });
            if (right < 0) return null;
            (columns[0], columns[right]) = (columns[right], columns[0]);

            double from = columns.Max(c => c.Min), to = columns.Min(c => c.Max);
            if (to < from - LengthTolerance) return null;
            var parts = new List<RobloxPart>();
            if (to - from > LengthTolerance)
                AddSlab(parts, columns[0].At + axis * to, columns[1].At + axis * to, columns[2].At + axis * to, axis, to - from);

            foreach (var (station, direction, heights) in new[]
            {
                (from, -axis, columns.Select(c => from - c.Min).ToArray()),
                (to, axis, columns.Select(c => c.Max - to).ToArray()),
            })
            {
                if (heights.All(h => h < LengthTolerance)) continue;
                // The right-angle column and one other reach equally far; the third is the apex.
                var apex = heights[1] < LengthTolerance ? 1 : 2;
                if (heights[apex] >= LengthTolerance || heights[0] < LengthTolerance
                    || Math.Abs(heights[0] - heights[3 - apex]) > LengthTolerance)
                    return null;
                AddCornerWedge(parts, columns[0].At + axis * station, columns[3 - apex].At - columns[0].At,
                    columns[apex].At - columns[0].At, direction * heights[0]);
            }
            return parts;
        }
        return null;
    }

    /// <summary>
    /// Thin slabs behind an open triangle mesh. Neighbouring halves of a flat rectangle become one block.
    /// </summary>
    public static List<RobloxPart> Surface(IReadOnlyList<Polygon> triangles)
    {
        var parts = new List<RobloxPart>();
        for (var i = 0; i < triangles.Count; i++)
        {
            var t = triangles[i];
            if (i + 1 < triangles.Count && triangles[i + 1] is var next && t.Normal.Dot(next.Normal) > 1 - 1e-9)
            {
                var shared = t.Vertices.Where(v => next.Vertices.Any(o => (o - v).Length < LengthTolerance)).ToList();
                if (shared.Count == 2)
                {
                    Vec3 Other(Polygon p) => p.Vertices.First(v => shared.All(s => (s - v).Length >= LengthTolerance));
                    if (Rectangle(new Polygon(t.Normal, [Other(t), shared[0], Other(next), shared[1]]), ShellThickness) is { } block)
                    {
                        parts.Add(block);
                        i++;
                        continue;
                    }
                }
            }
            AddSlab(parts, t.Vertices[0], t.Vertices[1], t.Vertices[2], t.Normal, ShellThickness);
        }
        return parts;
    }

    // Pyramid over the rectangle (corner, corner+side, corner+along), apex at corner+up.
    private static void AddCornerWedge(List<RobloxPart> parts, Vec3 corner, Vec3 side, Vec3 up, Vec3 along)
    {
        var y = up.Normalized();
        // The corner under the apex is (+X, -Y, -Z), so one base edge runs along -X and one along +Z.
        var (left, back) = (-side).Cross(y).Dot(along) > 0 ? (side, along) : (along, side);
        var center = corner + (left + back + up) * 0.5;
        parts.Add(new RobloxPart(PartKind.CornerWedge, new Vec3(left.Length, up.Length, back.Length), center,
            -left.Normalized(), y, back.Normalized()));
    }

    private static RobloxPart? Rectangle(Polygon face, double thickness, double slack = AngleTolerance)
    {
        var v = face.Vertices;
        if (v.Count != 4) return null;
        for (var i = 0; i < 4; i++)
        {
            var a = v[(i + 1) % 4] - v[i];
            var b = v[(i + 3) % 4] - v[i];
            if (Math.Abs(a.Dot(b)) > slack * a.Length * b.Length) return null;
        }
        var y = v[1] - v[0];
        var z = v[3] - v[0];
        var x = face.Normal;
        var center = v[0] + (y + z) * 0.5 - x * (thickness / 2);
        var unit = y.Normalized();
        return new RobloxPart(PartKind.Block, new Vec3(thickness, y.Length, z.Length), center, x, unit, x.Cross(unit));
    }

    /// <summary>
    /// One block around the whole brush, tilted to lie along whichever face and edge make it reach the least
    /// beyond the brush. A level box around a slanted trigger would be far larger than the trigger.
    /// </summary>
    public static RobloxPart Enclose(IReadOnlyList<Polygon> faces)
    {
        var vertices = faces.SelectMany(f => f.Vertices).ToList();
        RobloxPart Around(Vec3 x, Vec3 y, Vec3 z)
        {
            var center = default(Vec3);
            var size = new double[3];
            Vec3[] axes = [x, y, z];
            for (var i = 0; i < 3; i++)
            {
                double min = vertices.Min(v => v.Dot(axes[i])), max = vertices.Max(v => v.Dot(axes[i]));
                size[i] = max - min;
                center += axes[i] * ((min + max) / 2);
            }
            return new RobloxPart(PartKind.Block, new Vec3(size[0], size[1], size[2]), center, x, y, z);
        }

        var candidates = new List<RobloxPart> { Around(new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1)) };
        foreach (var face in faces)
            for (var i = 0; i < face.Vertices.Count; i++)
            {
                var x = face.Normal.Normalized();
                var edge = face.Vertices[(i + 1) % face.Vertices.Count] - face.Vertices[i];
                if (edge.Length < MinSize) continue;
                var y = edge.Normalized();
                candidates.Add(Around(x, y, x.Cross(y).Normalized()));
            }
        return candidates.MinBy(p => (Math.Round(Protrusion(faces, [p]), 3), p.Size.X * p.Size.Y * p.Size.Z))!;
    }

    /// <summary>Largest distance, in studs, that any part corner lies outside the source brush.</summary>
    public static double Protrusion(IReadOnlyList<Polygon> faces, IEnumerable<RobloxPart> parts) =>
        parts.SelectMany(p => p.Kind == PartKind.Cylinder ? p.Rim() : p.Corners())
            .Select(c => faces.Max(f => f.Normal.Dot(c - f.Vertices[0])))
            .DefaultIfEmpty(0).Max(d => Math.Max(d, 0));

    private static RobloxPart? TryBox(IReadOnlyList<Polygon> faces, double slack)
    {
        if (faces.Count != 6 || faces.Any(f => f.Vertices.Count != 4)) return null;
        var x = faces[0].Normal;
        var y = faces.Select(f => f.Normal).FirstOrDefault(n => Math.Abs(n.Dot(x)) < slack);
        if (y == default) return null;
        var z = x.Cross(y).Normalized();
        y = z.Cross(x);
        Vec3[] axes = [x, y, z];
        var along = 1 - Math.Max(1e-9, slack * slack);
        if (!axes.All(a => faces.Any(f => f.Normal.Normalized().Dot(a) > along) && faces.Any(f => f.Normal.Normalized().Dot(a) < -along)))
            return null;

        var vertices = faces.SelectMany(f => f.Vertices).ToList();
        var center = default(Vec3);
        var size = new double[3];
        for (var i = 0; i < 3; i++)
        {
            double min = vertices.Min(v => v.Dot(axes[i])), max = vertices.Max(v => v.Dot(axes[i]));
            size[i] = max - min;
            center += axes[i] * ((min + max) / 2);
        }
        return new RobloxPart(PartKind.Block, new Vec3(size[0], size[1], size[2]), center, x, y, z);
    }

    // Fills triangle abc with wedges reaching `thickness` behind it (against `normal`).
    private static void AddSlab(List<RobloxPart> parts, Vec3 a, Vec3 b, Vec3 c, Vec3 normal, double thickness, Func<Vec3, Vec3, bool>? keep = null)
    {
        // Order so that a is opposite the longest edge; its angle is the largest.
        double ab = (b - a).Length, bc = (c - b).Length, ca = (a - c).Length;
        if (ab > bc && ab >= ca) (a, b, c) = (c, a, b);
        else if (ca > bc && ca > ab) (a, b, c) = (b, c, a);

        // A triangle without a wide corner can be cut from any of its corners.
        if (keep != null && (b - a).Dot(c - a) / ((b - a).Length * (c - a).Length) > AngleTolerance)
            foreach (var (x, y, z) in new[] { (a, b, c), (b, c, a), (c, a, b) })
                if (!keep(y, z))
                {
                    (a, b, c) = (x, y, z);
                    break;
                }

        var u = b - a;
        var v = c - a;
        if (u.Length < MinSize || v.Length < MinSize) return;
        if (Math.Abs(u.Dot(v)) / (u.Length * v.Length) < AngleTolerance)
        {
            AddWedge(parts, a, b, c, normal, thickness);
            return;
        }
        var edge = c - b;
        var foot = b + edge * ((a - b).Dot(edge) / edge.Dot(edge));
        AddWedge(parts, foot, a, b, normal, thickness);
        AddWedge(parts, foot, a, c, normal, thickness);
    }

    // Right angle at r: p is the wedge's bottom-front vertex and q its top-back vertex.
    private static void AddWedge(List<RobloxPart> parts, Vec3 r, Vec3 p, Vec3 q, Vec3 normal, double thickness)
    {
        double height = (q - r).Length, depth = (r - p).Length;
        if (height < MinSize || depth < MinSize) return;
        var y = (q - r) / height;
        var z = (r - p) / depth;
        var x = y.Cross(z).Normalized();
        thickness = Math.Max(thickness, MinSize);
        var center = r + (q - r) * 0.5 + (p - r) * 0.5 - normal * (thickness / 2);
        parts.Add(new RobloxPart(PartKind.Wedge, new Vec3(thickness, height, depth), center, x, y, z));
    }
}
