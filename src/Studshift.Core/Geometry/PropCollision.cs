using System.Globalization;
using Studshift.Core.Assets;
using Studshift.Core.Formats;

namespace Studshift.Core.Geometry;

public static class PropCollision
{
    private const int SolidVPhysics = 6, SolidNone = 0;

    /// <summary>Adds one brush per convex collision piece of every solid prop. Returns the number of props added.</summary>
    public static int Add(MapModel map, AssetFileSystem assets)
    {
        var models = new Dictionary<string, List<List<Plane>>?>(StringComparer.OrdinalIgnoreCase);
        var unsupported = 0;
        var added = 0;
        var id = map.Brushes.Count == 0 ? 0 : map.Brushes.Max(b => b.Id);

        foreach (var prop in map.Entities.Where(e => e.ClassName.StartsWith("prop_", StringComparison.OrdinalIgnoreCase)))
        {
            var solid = int.TryParse(prop.Get("solid"), out var s) ? s : SolidNone;
            if (solid == SolidNone || prop.Get("model") is not { } model) continue;
            if (solid != SolidVPhysics)
            {
                unsupported++;
                continue;
            }
            if (!models.TryGetValue(model, out var pieces)) models[model] = pieces = Load(assets, model, map.Warnings);
            if (pieces is null) continue;

            var origin = Vector(prop.Get("origin"));
            var angles = Vector(prop.Get("angles"));
            var scale = double.TryParse(prop.Get("uniformscale"), CultureInfo.InvariantCulture, out var u) && u > 0 ? u : 1;
            foreach (var piece in pieces)
            {
                var sides = piece.Select(p =>
                {
                    var normal = Rotate(p.Normal, angles);
                    return new MapSide(new Plane(normal, p.Distance * scale + normal.Dot(origin)), "");
                }).ToList();
                map.Brushes.Add(new MapBrush(++id, sides, Contents.Solid, prop));
            }
            added++;
        }
        if (unsupported > 0) map.Warnings.Add($"{unsupported} props use bounding box collision, which is not exported yet.");
        return added;
    }

    private static List<List<Plane>>? Load(AssetFileSystem assets, string model, List<string> warnings)
    {
        var path = Path.ChangeExtension(model, ".phy").Replace('\\', '/');
        try
        {
            if (assets.TryRead(path) is { } asset) return Phy.Parse(asset.Data);
            warnings.Add($"Solid prop collision is missing: {path}");
        }
        catch (InvalidDataException e)
        {
            warnings.Add($"Could not read {path}: {e.Message}");
        }
        return null;
    }

    private static Vec3 Vector(string? text)
    {
        var v = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
        return v.Length == 3 ? new Vec3(v[0], v[1], v[2]) : default;
    }

    /// <summary>Source QAngle (pitch, yaw, roll): roll about X, then pitch about Y, then yaw about Z.</summary>
    public static Vec3 Rotate(Vec3 v, Vec3 angles)
    {
        const double rad = Math.PI / 180;
        var (sr, cr) = Math.SinCos(angles.Z * rad);
        v = new Vec3(v.X, v.Y * cr - v.Z * sr, v.Y * sr + v.Z * cr);
        var (sp, cp) = Math.SinCos(angles.X * rad);
        v = new Vec3(v.X * cp + v.Z * sp, v.Y, -v.X * sp + v.Z * cp);
        var (sy, cy) = Math.SinCos(angles.Y * rad);
        return new Vec3(v.X * cy - v.Y * sy, v.X * sy + v.Y * cy, v.Z);
    }
}
