using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class TerrainSimplifyTests
{
    /// <summary>A grid of triangles 8 by 8 studs apart, sheared so that no two make a rectangle.</summary>
    private static List<Polygon> Grid(Func<int, int, double> height)
    {
        Vec3 At(int x, int z) => new(x * 8 + z * 3, height(x, z), z * 8);
        Polygon Triangle(Vec3 a, Vec3 b, Vec3 c) => new((b - a).Cross(c - a).Normalized(), [a, b, c]);
        return [.. from x in Enumerable.Range(0, 4)
                   from z in Enumerable.Range(0, 4)
                   from t in new[] { Triangle(At(x, z), At(x, z + 1), At(x + 1, z + 1)), Triangle(At(x, z), At(x + 1, z + 1), At(x + 1, z)) }
                   select t];
    }

    private static double Rough(int x, int z) => (x * x * 7 + z * z * z * 3 + x * z * 5 + x * x * z * z) % 11;

    private static double Area(IEnumerable<Polygon> triangles) =>
        triangles.Sum(t => (t.Vertices[1] - t.Vertices[0]).Cross(t.Vertices[2] - t.Vertices[0]).Length / 2);

    [Fact]
    public void NearlyFlatGroundNeedsFewerTrianglesAndStaysWithinTheTolerance()
    {
        var grid = Grid((x, z) => (x + z) % 2 * 0.1);
        var simple = TerrainSimplify.Simplify(grid, 0.25);

        Assert.True(simple.Count <= grid.Count * 0.6, $"{simple.Count} of {grid.Count}");
        Assert.All(simple, t => Assert.True(t.Normal.Y > 0.99));
        // Every corner that was there before is still within the tolerance of the ground.
        Assert.All(grid.SelectMany(t => t.Vertices), p => Assert.Contains(simple, t => TerrainSimplify.Distance(p, t) <= 0.25 + 1e-9));
        // The outline is where it was, so nothing opens up beside it.
        Assert.InRange(Area(simple), Area(grid) * 0.99, Area(grid) * 1.01);
    }

    [Fact]
    public void BumpsAboveTheToleranceAndSurfSlopesAreKept()
    {
        var bumpy = Grid((x, z) => Rough(x, z));
        Assert.Equal(bumpy.Count, TerrainSimplify.Simplify(bumpy, 0.25).Count);

        // A slope steep enough to surf, with a ripple that would be smoothed away on flat ground.
        var ramp = Grid((x, z) => x * 12 + Rough(x, z) * 0.1);
        Assert.Equal(ramp.Count, TerrainSimplify.Simplify(ramp, 0.25).Count);
    }

    [Fact]
    public void AZeroToleranceLeavesTheGroundAlone()
    {
        var grid = Grid((_, _) => 0);
        Assert.Same(grid, TerrainSimplify.Simplify(grid, 0));
    }
}
