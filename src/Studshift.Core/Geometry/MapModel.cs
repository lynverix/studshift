namespace Studshift.Core.Geometry;

public sealed record MapSide(Plane Plane, string Material, bool Displacement = false);

/// <summary>A convex brush in Source units and axes.</summary>
public sealed record MapBrush(int Id, IReadOnlyList<MapSide> Sides, int Contents, MapEntity? Entity);

public sealed record MapEntity(IReadOnlyList<KeyValuePair<string, string>> Properties)
{
    public string? Get(string key) =>
        Properties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;

    public string ClassName => Get("classname") ?? "";
}

/// <summary>Input-independent map representation.</summary>
public sealed class MapModel
{
    /// <summary>Solid displacement triangles; only compiled maps supply them.</summary>
    public List<Polygon> Terrain { get; } = [];
    public required string Name { get; init; }
    public List<MapBrush> Brushes { get; } = [];
    public List<MapEntity> Entities { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <summary>
    /// Adds entities that only the decompiled VMF lists (e.g. prop_static, which the BSP keeps in the
    /// game lump). Classes present in the compiled entity lump are left to the BSP.
    /// </summary>
    public static int AddRecoveredEntities(MapModel compiled, MapModel decompiled)
    {
        var known = compiled.Entities.Select(e => e.ClassName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var brushOwners = decompiled.Brushes.Select(b => b.Entity).OfType<MapEntity>()
            .ToHashSet<MapEntity>(ReferenceEqualityComparer.Instance);
        var recovered = decompiled.Entities.Where(e => !known.Contains(e.ClassName) && !brushOwners.Contains(e)).ToList();
        compiled.Entities.AddRange(recovered);
        return recovered.Count;
    }
}

/// <summary>Source contents flags (BSP brushes). VMF brushes use 0.</summary>
public static class Contents
{
    public const int Solid = 0x1, Window = 0x2, Grate = 0x8, Slime = 0x10, Water = 0x20,
        PlayerClip = 0x10000, MonsterClip = 0x20000, Ladder = 0x20000000;
}
