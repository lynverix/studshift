using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class BakedLightTests
{
    private static Lightmap Map(Func<int, int, double> light) => new(9, 9,
        [.. Enumerable.Range(0, 81).Select(i => new Vec3(1, 1, 1) * light(i % 9, i / 9))], []);

    [Fact]
    public void CutsOnlyWhereTheLightChanges()
    {
        Assert.Single(BakedLight.Cells(Map((_, _) => 0.5)));
        var spot = BakedLight.Cells(Map((s, t) => s == 2 && t == 2 ? 1 : 0));
        Assert.True(spot.Count > 4);
        // Every part of the lightmap is still covered once.
        Assert.Equal(64, spot.Sum(c => (c.S1 - c.S0) * (c.T1 - c.T0)));
    }

    [Fact]
    public void MoreDetailCutsFiner()
    {
        var counts = Enumerable.Range(1, BakedLight.MostDetail).Select(d => BakedLight.Cells(Map((s, t) => 0.3 + 0.05 * Math.Sin(s * t)), d).Count).ToList();
        Assert.Equal(counts.Order(), counts);
        Assert.True(counts[^1] > counts[0]);
    }

    [Fact]
    public void ReadsPropLightingAtTwiceTheStoredBrightness()
    {
        var file = new byte[40 + 28 + 4];
        foreach (var (at, value) in new[] { (12, 4), (20, 1), (44, 1), (48, 68) }) BitConverter.GetBytes(value).CopyTo(file, at);
        new byte[] { 0, 51, 255, 255 }.CopyTo(file, 68);
        var colour = PropVisuals.ReadLighting(file, [1])![0][0];
        Assert.Equal(1, colour.X);
        Assert.Equal(BakedLight.Lift(0.4), colour.Y, 6);
        Assert.Equal(0, colour.Z);
        Assert.Null(PropVisuals.ReadLighting(file, [2]));
    }

    [Fact]
    public void SamplesInDisplaySpace()
    {
        var colour = BakedLight.At(Map((s, _) => s / 8.0), 8, 3);
        Assert.Equal(1, colour.X, 6);
        Assert.Equal(BakedLight.Lift(Math.Pow(0.5, 1 / 2.2)), BakedLight.At(Map((_, _) => 0.5), 20, -1).Y, 6);
    }
}
