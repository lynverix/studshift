using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class TerrainTests
{
    private static Polygon Triangle(Vec3 a, Vec3 b, Vec3 c)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        return new Polygon(normal, [a, b, c]);
    }

    [Fact]
    public void FlatRectanglesMergeAndNoSlabRisesAboveItsSurface()
    {
        Vec3 a = new(0, 0, 0), b = new(4, 0, 0), c = new(4, 0, -4), d = new(0, 0, -4);
        var square = PartDecomposer.Surface([Triangle(a, b, c), Triangle(a, c, d)]);
        var block = Assert.Single(square);
        Assert.Equal(PartKind.Block, block.Kind);
        Assert.All(block.Corners(), p => Assert.InRange(p.Y, -0.0101, 1e-9));

        var slope = Triangle(new(0, 0, 0), new(6, 2, 1), new(1, 1, -5));
        var wedges = PartDecomposer.Surface([slope]);
        Assert.Equal(2, wedges.Count);
        Assert.True(PartDecomposer.Protrusion([slope], wedges) < 1e-6);
    }

    [Fact]
    public void TerrainIsExportedSolidAndSteepPartsAreSurf()
    {
        var map = new MapModel { Name = "m" };
        map.Terrain.Add(Triangle(new(0, 0, 0), new(64, 0, 0), new(0, 64, 0)));
        map.Terrain.Add(Triangle(new(0, 0, 0), new(64, 0, 0), new(0, 32, 64)));

        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(map));
        var parts = root.Children.Single(c => c.Name == "Terrain").Children;

        Assert.All(parts, p => Assert.True(p.CanCollide));
        Assert.Contains(parts, p => p.Name == "Surf");
        Assert.Contains(parts, p => p.Name == "Terrain");
        Assert.Equal(parts.Count, report.Categories["Terrain"]);
    }
}
