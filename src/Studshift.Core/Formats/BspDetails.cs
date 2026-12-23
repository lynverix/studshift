using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

public sealed partial class Bsp
{
    private const int LumpOverlays = 45, OverlaySize = 352;
    // Source units a detail is raised off its surface so the two do not flicker.
    public const double DetailLift = 1;

    /// <summary>
    /// info_overlay quads. The game bends them over the faces they list; here each stays flat, which is
    /// exact on a flat wall.
    /// </summary>
    public List<BspFace> Overlays()
    {
        var lump = Lump(LumpOverlays);
        var materials = MaterialNames();
        var result = new List<BspFace>();
        for (var at = 0; at + OverlaySize <= lump.Length; at += OverlaySize)
        {
            var o = lump.Slice(at, OverlaySize);
            var texinfo = (short)UShort(o, 4);
            Vec3 Vector(ReadOnlySpan<byte> s, int i) => new(Float(s, i), Float(s, i + 4), Float(s, i + 8));
            // Four (x, y) points in the overlay's own plane; the spare z values carry its horizontal axis.
            var points = new Vec3[4];
            for (var i = 0; i < 4; i++) points[i] = Vector(o, 280 + i * 12);
            var origin = Vector(o, 328);
            var normal = Vector(o, 340).Normalized();
            var u = new Vec3(points[0].Z, points[1].Z, points[2].Z).Normalized();
            var v = normal.Cross(u).Normalized() * (points[3].Z == 1 ? -1 : 1);
            double u0 = Float(o, 264), u1 = Float(o, 268), v0 = Float(o, 272), v1 = Float(o, 276);
            result.Add(new BspFace(
                [.. points.Select(p => origin + u * p.X + v * p.Y + normal * DetailLift)],
                [(u0, v0), (u0, v1), (u1, v1), (u1, v0)], normal, materials(texinfo), default, null, Solid: false));
        }
        return result;
    }
}
