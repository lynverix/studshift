using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// Water as Roblox terrain. A script in the model (terrainwater.lua, from the user) fills every part of this name with
/// terrain water when the map loads, and removes the part.
/// </summary>
public static class TerrainWater
{
    public const string PartName = "TerrainWater", ScriptName = "TerrainWaterScript";
    // Filling a very large block at once may be refused, so blocks are cut into pieces of at most this many studs.
    private const double MaxSide = 512;

    /// <param name="color">The map's own water colour, if it is not the blue the script has.</param>
    public static RobloxInstance Script(double[]? color = null)
    {
        using var reader = new StreamReader(typeof(TerrainWater).Assembly.GetManifestResourceStream("terrainwater.lua")!);
        var source = reader.ReadToEnd();
        if (color != null)
            source = source.Replace("Color3.fromRGB(66, 94, 118)", $"Color3.fromRGB({string.Join(", ", color.Select(c => (int)Math.Round(c * 255)))})");
        return new RobloxInstance("Script", ScriptName) { Source = source };
    }

    /// <summary>The same water in shapes the script can fill: it knows blocks and wedges, but not corner wedges.</summary>
    public static List<RobloxPart> Fillable(IReadOnlyList<RobloxPart> parts, Func<RobloxPart> box) =>
        [.. (parts.Any(p => p.Kind == PartKind.CornerWedge) ? [box()] : parts).SelectMany(Pieces)];

    private static IEnumerable<RobloxPart> Pieces(RobloxPart part)
    {
        if (part.Kind != PartKind.Block) return [part];
        static int Count(double side) => (int)Math.Max(1, Math.Ceiling(side / MaxSide));
        var (nx, ny, nz) = (Count(part.Size.X), Count(part.Size.Y), Count(part.Size.Z));
        var size = new Vec3(part.Size.X / nx, part.Size.Y / ny, part.Size.Z / nz);
        return from x in Enumerable.Range(0, nx)
               from y in Enumerable.Range(0, ny)
               from z in Enumerable.Range(0, nz)
               select part with
               {
                   Size = size,
                   Position = part.Position + part.X * (size.X * (x - (nx - 1) / 2.0)) + part.Y * (size.Y * (y - (ny - 1) / 2.0)) + part.Z * (size.Z * (z - (nz - 1) / 2.0)),
               };
    }
}
