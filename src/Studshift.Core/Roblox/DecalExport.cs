using System.Globalization;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>infodecal entities as quads on the nearest drawn surface, sized like the game sizes them.</summary>
public static class DecalExport
{
    private const double Reach = 4; // Source units between a decal entity and its surface

    public static List<BspFace> Faces(
        IEnumerable<MapEntity> entities, IReadOnlyList<BspFace> surfaces, AssetFileSystem assets, ICollection<string> notApplied)
    {
        var result = new List<BspFace>();
        foreach (var entity in entities.Where(e => e.ClassName.Equals("infodecal", StringComparison.OrdinalIgnoreCase)))
        {
            var material = (entity.Get("texture") ?? "").Replace('\\', '/').ToLowerInvariant();
            var at = (entity.Get("origin") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => double.TryParse(t, CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray();
            if (material.Length == 0 || at.Length != 3 || at.Any(double.IsNaN)) continue;
            var origin = new Vec3(at[0], at[1], at[2]);
            var surface = surfaces.Where(f => Inside(f, origin))
                .Select(f => (Face: f, Distance: Math.Abs((origin - f.Vertices[0]).Dot(f.Normal))))
                .Where(x => x.Distance <= Reach).OrderBy(x => x.Distance).FirstOrDefault().Face;
            if (surface is null || Size(material, assets) is not { } size)
            {
                notApplied.Add($"{material}: decal not placed ({(surface is null ? "no surface beside it" : "texture not read")})");
                continue;
            }
            var normal = surface.Normal.Normalized();
            var upright = Math.Abs(normal.Z) < 0.7 ? new Vec3(0, 0, 1) : new Vec3(0, 1, 0);
            var up = (upright - normal * upright.Dot(normal)).Normalized();
            var right = up.Cross(normal);
            var middle = origin + normal * (Bsp.DetailLift - (origin - surface.Vertices[0]).Dot(normal));
            Vec3 Corner(double x, double y) => middle + right * (x * size.Width / 2) + up * (y * size.Height / 2);
            result.Add(new BspFace([Corner(-1, 1), Corner(1, 1), Corner(1, -1), Corner(-1, -1)],
                [(0, 0), (1, 0), (1, 1), (0, 1)], normal, material, default, null, Solid: false));
        }
        return result;
    }

    private static bool Inside(BspFace face, Vec3 point)
    {
        var side = 0;
        for (var i = 0; i < face.Vertices.Count; i++)
        {
            var (a, b) = (face.Vertices[i], face.Vertices[(i + 1) % face.Vertices.Count]);
            var turn = (b - a).Cross(point - a).Dot(face.Normal);
            if (Math.Abs(turn) < 1e-6) continue;
            if (side != 0 && Math.Sign(turn) != side) return false;
            side = Math.Sign(turn);
        }
        return true;
    }

    private static (double Width, double Height)? Size(string material, AssetFileSystem assets)
    {
        string? Text(string path) => assets.TryRead(path) is { } a ? System.Text.Encoding.UTF8.GetString(a.Data) : null;
        try
        {
            if (Text($"materials/{material}.vmt") is not { } text) return null;
            var vmt = Vmt.Parse(text, Text);
            if (vmt.Get("$basetexture") is not { } reference || assets.TryRead(Vmt.TexturePath(reference)) is not { } texture) return null;
            var vtf = Vtf.Parse(texture.Data);
            var scale = double.TryParse(vmt.Get("$decalscale"), CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1;
            return (vtf.Width * scale, vtf.Height * scale);
        }
        catch (InvalidDataException) { return null; }
    }
}
