using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class PartCountTests
{
    private static MapBrush Box(int id, double x, double to, double top = 16, double inset = 0) => new(id,
        [.. new (Vec3 N, double D)[] { (new(1, 0, 0), to), (new(-1, 0, 0), -x), (new(0, 1, 0), 16 - inset), (new(0, -1, 0), -inset), (new(0, 0, 1), top), (new(0, 0, -1), -inset) }
            .Select(p => new MapSide(new Plane(p.N, p.D), ""))], 1, null);

    private static (List<RobloxPart> Parts, CollisionReport Report) Export(params MapBrush[] brushes)
    {
        var map = new MapModel { Name = "m" };
        map.Brushes.AddRange(brushes);
        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16));
        return ([.. root.Children.Where(c => c.Name == "Collision").SelectMany(f => f.Children).Select(c => c.Part!)], report);
    }

    [Fact]
    public void TouchingBlocksWithTheSameCrossSectionAreJoined()
    {
        var (parts, report) = Export(Box(1, 0, 32), Box(2, 32, 80), Box(3, 80, 96), Box(4, 128, 160));

        Assert.Equal(2, parts.Count);
        var long_ = parts.MaxBy(p => p.Size.X * p.Size.Y * p.Size.Z)!;
        Assert.Equal(6, long_.Corners().Max(c => c.X) - long_.Corners().Min(c => c.X), 6);
        Assert.Equal(2, report.Parts);
    }

    [Fact]
    public void ABrushBuriedInOthersIsLeftOutAndOneThatShowsIsKept()
    {
        // Brush 3 lies inside 1 and 2 together, though inside neither alone. Brush 4 sticks out of the top.
        var (parts, report) = Export(Box(1, 0, 64, 64), Box(2, 64, 128, 64), Box(3, 48, 80, 32, 4), Box(4, 48, 80, 80, 4));

        Assert.Equal(1, report.Skipped["inside other brushes"]);
        Assert.Equal(3, report.Exported);
        Assert.NotEmpty(parts);
    }

    [Fact]
    public void TerrainBuriedInABrushIsLeftOut()
    {
        var map = new MapModel { Name = "m" };
        map.Brushes.Add(Box(1, 0, 64, 64));
        Polygon Floor(double z) => new(new Vec3(0, 0, 1), [new(4, 4, z), new(12, 4, z), new(4, 12, z)]);
        map.Terrain.AddRange([Floor(32), Floor(80)]);

        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16));

        Assert.Equal(1, report.Skipped["terrain triangle inside brushes"]);
        Assert.Single(root.Children.Single(c => c.Name == "Terrain").Children);
    }

    [Fact]
    public void AShellLosesOnlyItsBuriedFaces()
    {
        var faces = BrushBuilder.Build([.. Box(1, 0, 32).Sides.Select(s => s.Plane)])!;
        var all = PartDecomposer.Shell(faces);
        var some = PartDecomposer.Shell(faces, new HashSet<Polygon>([faces[0]], ReferenceEqualityComparer.Instance));

        Assert.Equal(all.Count - 1, some.Count);
    }
}
