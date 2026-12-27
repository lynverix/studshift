using System.Globalization;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>The map's beams and lasers that are on when it starts, as thin glowing parts nobody can touch.</summary>
public static class BeamExport
{
    public const string FolderName = "Beams";
    private const double MaxLength = 2048;

    public static RobloxInstance? Export(MapModel map, CoordinateTransform transform)
    {
        var folder = new RobloxInstance("Folder", FolderName);
        foreach (var entity in map.Entities)
        {
            var laser = entity.ClassName.Equals("env_laser", StringComparison.OrdinalIgnoreCase);
            if (!laser && !entity.ClassName.Equals("env_beam", StringComparison.OrdinalIgnoreCase)) continue;
            // Spawnflag 1 means the beam is on when the map starts.
            if (((int)Number(entity, "spawnflags", 0) & 1) == 0) continue;
            var from = laser ? Point(entity.Get("origin")) : Named(map, entity.Get("LightningStart")) ?? Point(entity.Get("origin"));
            var to = laser ? Named(map, entity.Get("LaserTarget")) : Named(map, entity.Get("LightningEnd")) ?? Point(entity.Get("targetpoint"));
            if (from is not { } a || to is not { } b || (b - a).Length * transform.Scale is < 0.05 or > MaxLength) continue;

            var back = CoordinateTransform.Direction(b - a).Normalized();
            var x = (Math.Abs(back.Y) > 0.99 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0).Cross(back)).Normalized();
            var width = Math.Max(0.05, Number(entity, laser ? "width" : "BoltWidth", 2) * transform.Scale);
            var colour = (entity.Get("rendercolor") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => byte.TryParse(t, out var c) ? c : (byte)255).ToArray();
            folder.Children.Add(new RobloxInstance("Part", "Beam")
            {
                Part = new RobloxPart(PartKind.Block, new Vec3(width, width, (b - a).Length * transform.Scale), transform.Point((a + b) * 0.5), x, back.Cross(x), back),
                CanCollide = false, Neon = true, Color = colour.Length == 3 ? (colour[0], colour[1], colour[2]) : ((byte)255, (byte)255, (byte)255),
                // Source adds the beam's light to what is behind it, so even a full one looks see-through.
                Transparency = Math.Round(1 - Math.Clamp(Number(entity, "renderamt", 255) / 255, 0.1, 1) * 0.7, 3),
            });
        }
        return folder.Children.Count > 0 ? folder : null;
    }

    private static Vec3? Named(MapModel map, string? name) => string.IsNullOrEmpty(name) ? null
        : Point(map.Entities.FirstOrDefault(e => name.Equals(e.Get("targetname"), StringComparison.OrdinalIgnoreCase))?.Get("origin"));

    private static Vec3? Point(string? text)
    {
        var v = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : double.NaN).ToArray();
        return v.Length == 3 && !v.Any(double.IsNaN) ? new Vec3(v[0], v[1], v[2]) : null;
    }

    private static double Number(MapEntity entity, string key, double fallback) =>
        double.TryParse(entity.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : fallback;
}
