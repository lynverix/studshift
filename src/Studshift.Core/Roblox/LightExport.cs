using System.Globalization;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <param name="Angle">Full cone angle of a SpotLight in degrees; null for a PointLight.</param>
public sealed record RobloxLight((byte R, byte G, byte B) Color, double Brightness, double Range, double? Angle = null);

/// <summary>
/// The map's light and light_spot entities as invisible parts holding Roblox lights. Roblox cannot
/// bake lighting, so brightness and range are approximations of Source's falloff.
/// </summary>
public static class LightExport
{
    private const double MaxRange = 120; // Roblox's limit for PointLight and SpotLight
    private const double Cutoff = 25; // the Source intensity, out of 255, treated as the edge of a light
    private const double MergeStuds = 8;

    private sealed record Source(Vec3 Position, RobloxLight Light, Vec3? Direction);

    public static (RobloxInstance? Folder, int Entities) Export(MapModel map, CoordinateTransform transform)
    {
        var lights = map.Entities.Select(e => Read(e, transform)).OfType<Source>().ToList();
        if (lights.Count == 0) return (null, 0);
        var folder = new RobloxInstance("Folder", "Lights");
        // Mappers often pack many lamps into one fitting; Roblox slows down with each light, so they are merged.
        static long Cell(double v) => (long)Math.Floor(v / MergeStuds);
        foreach (var group in lights.GroupBy(l => (Cell(l.Position.X), Cell(l.Position.Y), Cell(l.Position.Z), l.Light.Color, l.Light.Angle, l.Direction)))
        {
            var position = group.Select(l => l.Position).Aggregate((a, b) => a + b) / group.Count();
            var light = group.First().Light with
            {
                Brightness = Math.Min(4, group.First().Light.Brightness * Math.Sqrt(group.Count())),
                Range = group.Max(l => l.Light.Range),
            };
            // A SpotLight shines from the part's front face, which looks along -Z.
            var back = group.Key.Direction is { } d ? d * -1 : new Vec3(0, 0, 1);
            var x = (Math.Abs(back.Y) > 0.99 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0).Cross(back)).Normalized();
            var part = new RobloxPart(PartKind.Block, new Vec3(0.2, 0.2, 0.2), position, x, back.Cross(x), back);
            var holder = new RobloxInstance("Part", "Light") { Part = part, CanCollide = false, Transparency = 1 };
            holder.Children.Add(new RobloxInstance(light.Angle is null ? "PointLight" : "SpotLight", "Light") { Light = light });
            folder.Children.Add(holder);
        }
        return (folder, lights.Count);
    }

    private static Source? Read(MapEntity entity, CoordinateTransform transform)
    {
        var spot = entity.ClassName.Equals("light_spot", StringComparison.OrdinalIgnoreCase);
        if (!spot && !entity.ClassName.Equals("light", StringComparison.OrdinalIgnoreCase)) return null;
        // A named light with spawnflag 1 starts switched off.
        if (entity.Get("targetname") != null && (Number(entity, "spawnflags") is { } flags && ((int)flags & 1) != 0)) return null;
        var color = Numbers(entity.Get("_light"));
        var origin = Numbers(entity.Get("origin"));
        if (color.Length < 3 || origin.Length != 3) return null;
        var brightness = color.Length >= 4 ? color[3] : 200;

        // VRAD: intensity(d) = brightness * f(100) / f(d), with f(d) = constant + linear d + quadratic d^2.
        double constant = Number(entity, "_constant_attn") ?? 0, linear = Number(entity, "_linear_attn") ?? 0,
            quadratic = Number(entity, "_quadratic_attn") ?? 1;
        if (constant <= 0 && linear <= 0 && quadratic <= 0) constant = 1;
        double Falloff(double d) => constant + linear * d + quadratic * d * d;
        double Intensity(double d) => brightness * Falloff(100) / Math.Max(1e-6, Falloff(d));
        double fifty = Number(entity, "_fifty_percent_distance") ?? 0, zero = Number(entity, "_zero_percent_distance") ?? 0;
        double units;
        if (fifty > 0) units = zero > fifty ? zero : fifty * 2;
        else
        {
            units = 16;
            while (units < 8192 && Intensity(units) > Cutoff) units *= 1.1;
        }
        var range = Math.Min(MaxRange, units * transform.Scale);
        var middle = fifty > 0 ? brightness / 2 : Intensity(Math.Min(range, 60) / transform.Scale / 2);

        Vec3? direction = null;
        double? angle = null;
        if (spot)
        {
            var angles = Numbers(entity.Get("angles"));
            var pitch = (Number(entity, "pitch") ?? (angles.Length == 3 ? angles[0] : -90)) * Math.PI / 180;
            var yaw = (angles.Length == 3 ? angles[1] : 0) * Math.PI / 180;
            direction = CoordinateTransform.Direction(new Vec3(
                Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch)));
            angle = Math.Clamp(2 * (Number(entity, "_cone") ?? 45), 1, 180);
        }
        byte Channel(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
        return new Source(transform.Point(new Vec3(origin[0], origin[1], origin[2])),
            new RobloxLight((Channel(color[0]), Channel(color[1]), Channel(color[2])), Math.Round(Math.Clamp(middle / 128, 0.3, 4), 2),
                Math.Round(range, 2), angle), direction);
    }

    private static double? Number(MapEntity entity, string key) =>
        double.TryParse(entity.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    private static double[] Numbers(string? text) =>
        [.. (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0)];
}
