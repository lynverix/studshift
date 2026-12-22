using System.Globalization;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>Hammer units, Z-up to studs, Y-up.</summary>
public sealed record CoordinateTransform(double Scale)
{
    public const double StrafesNet = 1.0 / 16;
    public const double Source2Roblox = 1.0 / 12;

    public Vec3 Point(Vec3 v) => Direction(v) * Scale;
    public static Vec3 Direction(Vec3 v) => new(v.X, v.Z, -v.Y);

    public Polygon Apply(Polygon p) => new(Direction(p.Normal), [.. p.Vertices.Select(Point)]);

    /// <summary>"strafesnet", "source2roblox", a decimal, or a fraction such as "1/16" (studs per unit).</summary>
    public static double ParseScale(string text)
    {
        if (text.Equals("strafesnet", StringComparison.OrdinalIgnoreCase)) return StrafesNet;
        if (text.Equals("source2roblox", StringComparison.OrdinalIgnoreCase)) return Source2Roblox;
        var parts = text.Split('/');
        double value = double.NaN;
        if (parts.Length <= 2 && double.TryParse(parts[0], CultureInfo.InvariantCulture, out var n))
            value = parts.Length == 1 ? n : double.TryParse(parts[1], CultureInfo.InvariantCulture, out var d) ? n / d : double.NaN;
        return double.IsFinite(value) && value > 0 ? value : throw new FormatException($"Invalid scale: {text}");
    }
}
