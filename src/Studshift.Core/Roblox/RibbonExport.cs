using System.Globalization;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// Ropes, chains and spotlight beams. CS:S draws each as a flat strip that turns to face the player; here each is two
/// strips that cross along its length, so it can be seen from every side.
/// </summary>
public static class RibbonExport
{
    private const int RopePoints = 10;
    private const string BeamMaterial = "sprites/glow_test02";

    public static List<BspFace> Ropes(IReadOnlyList<MapEntity> entities, AssetFileSystem assets)
    {
        var result = new List<BspFace>();
        var shapes = new Dictionary<string, (double Height, double Turn, bool TwoSided)>(StringComparer.OrdinalIgnoreCase);
        foreach (var rope in entities.Where(e => e.ClassName.ToLowerInvariant() is "move_rope" or "keyframe_rope"))
        {
            if (rope.Get("NextKey") is not { Length: > 0 } next || Point(rope.Get("origin")) is not { } from
                || Point(entities.FirstOrDefault(e => next.Equals(e.Get("targetname"), StringComparison.OrdinalIgnoreCase))?.Get("origin")) is not { } to
                || (to - from).Length < 1) continue;
            var material = AssetFileSystem.Normalize(rope.Get("RopeMaterial") is { Length: > 0 } named ? named : "cable/cable");
            if (material.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase)) material = material[..^4];
            if (!shapes.TryGetValue(material, out var shape)) shapes[material] = shape = Shape(material, assets);

            // The game takes 100 off the slack, so an ordinary rope is pulled straight.
            var length = (to - from).Length + Number(rope, "Slack", 0) - 100;
            // Four pixels of the picture's height to a unit, at a texture scale of 1.
            var repeats = 4 / Math.Clamp(Number(rope, "TextureScale", 4), 0.1, 10) * Math.Max(1, Math.Abs(length)) / shape.Height;
            var points = Hang(from, to, length);
            var width = Math.Max(0.5, Number(rope, "Width", 2));
            for (var i = 1; i < points.Count; i++)
                Cross(result, points[i - 1], points[i], width, width, repeats * (i - 1) / (points.Count - 1), repeats * i / (points.Count - 1), shape.Turn, material, shape.TwoSided);
        }
        return result;
    }

    /// <summary>The beams of the point_spotlights that are on when the map starts.</summary>
    public static List<BspFace> Spotlights(IReadOnlyList<MapEntity> entities)
    {
        var result = new List<BspFace>();
        foreach (var lamp in entities.Where(e => e.ClassName.Equals("point_spotlight", StringComparison.OrdinalIgnoreCase)))
        {
            if (((int)Number(lamp, "spawnflags", 0) & 1) == 0 || Point(lamp.Get("origin")) is not { } from) continue;
            var (length, width) = (Number(lamp, "SpotlightLength", 500), Math.Min(102.3, Number(lamp, "SpotlightWidth", 50)));
            if (length <= 0) length = 500;
            if (width <= 0) width = 10;
            var ahead = PropCollision.Rotate(new Vec3(1, 0, 0), Point(lamp.Get("angles")) ?? default);
            var colour = Point(lamp.Get("rendercolor")) is { } c ? c / 255 : new Vec3(1, 1, 1);
            Cross(result, from, from + ahead * length, width, width, 0, 1, 0, BeamMaterial, twoSided: false,
                // The game draws every beam at brightness 64 of 255. Two strips share it here.
                new Paint(Math.Clamp(colour.X, 0, 1), Math.Clamp(colour.Y, 0, 1), Math.Clamp(colour.Z, 0, 1), 0.25));
        }
        return result;
    }

    /// <summary>Points along a rope of this length between two ends. A rope with no length to spare is straight.</summary>
    public static List<Vec3> Hang(Vec3 from, Vec3 to, double length)
    {
        var (across, rise) = (new Vec3(to.X - from.X, to.Y - from.Y, 0).Length, to.Z - from.Z);
        var flat = Math.Sqrt(Math.Max(0, length * length - rise * rise));
        if (length <= (to - from).Length + 0.5 || across < 1) return [from, to];
        // A parabola is close to how a rope hangs, unless it is very loose.
        var sag = Math.Sqrt(3 * across * (flat - across) / 8);
        return [.. Enumerable.Range(0, RopePoints).Select(i => (double)i / (RopePoints - 1))
            .Select(t => from + (to - from) * t - new Vec3(0, 0, 4 * sag * t * (1 - t)))];
    }

    private static void Cross(List<BspFace> into, Vec3 a, Vec3 b, double wideA, double wideB, double startV, double endV, double turn,
        string material, bool twoSided, Paint? paint = null)
    {
        var along = (b - a).Normalized();
        var first = (Math.Abs(along.Z) > 0.99 ? new Vec3(1, 0, 0) : along.Cross(new Vec3(0, 0, 1))).Normalized();
        foreach (var side in new[] { first, along.Cross(first).Normalized() })
        {
            var normal = along.Cross(side).Normalized();
            Vec3[] corners = [a - side * (wideA / 2), a + side * (wideA / 2), b + side * (wideB / 2), b - side * (wideB / 2)];
            (double U, double V)[] uvs = [Turned(0, startV), Turned(1, startV), Turned(1, endV), Turned(0, endV)];
            into.Add(new BspFace(corners, uvs, normal, material, new Vec3(0.2, 0.2, 0.2), null, Solid: false, Colors: [Grey, Grey, Grey, Grey], Paint: paint));
            if (!twoSided) into.Add(into[^1] with { Normal = normal * -1 });
        }

        (double, double) Turned(double u, double v)
        {
            var (cos, sin) = (Math.Round(Math.Cos(turn), 9), Math.Round(Math.Sin(turn), 9));
            return (0.5 + (u - 0.5) * cos - (v - 0.5) * sin, 0.5 + (u - 0.5) * sin + (v - 0.5) * cos);
        }
    }

    // Only for ropes whose material is not unlit: their light in the map is not worked out.
    private static readonly Vec3 Grey = new(0.6, 0.6, 0.6);

    private static (double, double, bool) Shape(string material, AssetFileSystem assets)
    {
        try
        {
            string? Read(string path) => assets.TryRead(path) is { } asset ? System.Text.Encoding.UTF8.GetString(asset.Data) : null;
            if (Read($"materials/{material}.vmt") is not { } text) return (64, 0, false);
            var vmt = Vmt.Parse(text, Read);
            var words = (vmt.Get("$basetexturetransform") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindIndex(words, w => w.Equals("rotate", StringComparison.OrdinalIgnoreCase));
            var turn = at >= 0 && at + 1 < words.Length && double.TryParse(words[at + 1], CultureInfo.InvariantCulture, out var degrees) ? degrees * Math.PI / 180 : 0;
            var height = vmt.Get("$basetexture") is { } picture && assets.TryRead(Vmt.TexturePath(picture)) is { } file ? Vtf.Parse(file.Data).Height : 64;
            return (height, turn, vmt.IsSet("$nocull"));
        }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { return (64, 0, false); }
    }

    private static Vec3? Point(string? text)
    {
        var v = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN).ToArray();
        return v.Length == 3 && v.All(double.IsFinite) ? new Vec3(v[0], v[1], v[2]) : null;
    }

    private static double Number(MapEntity entity, string key, double fallback) =>
        double.TryParse(entity.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : fallback;
}
