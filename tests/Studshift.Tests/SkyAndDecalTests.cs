using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class SkyAndDecalTests
{
    [Fact]
    public void HalfHeightSkySidesAreMadeSquareByCarryingTheBottomRowDown()
    {
        var (size, rgba) = SkyExport.Square([1, 0, 0, 0, 2, 0, 0, 0], 2, 1, turned: false);

        Assert.Equal(2, size);
        Assert.Equal([1, 0, 0, 255, 2, 0, 0, 255, 1, 0, 0, 255, 2, 0, 0, 255], rgba);
        Assert.Equal([2, 1, 2, 1], SkyExport.Square([1, 0, 0, 0, 2, 0, 0, 0], 2, 1, turned: true).Rgba.Where((_, i) => i % 4 == 0));
    }

    [Fact]
    public void SkyFacesAreRenamedForRoblox()
    {
        using var temp = new TempDir();
        foreach (var suffix in new[] { "rt", "lf", "bk", "ft", "up" })
        {
            temp.Write($"materials/skybox/s{suffix}.vmt", $"UnlitGeneric {{ \"$basetexture\" \"skybox/s{suffix}\" }}");
            File.WriteAllBytes(temp.At("materials", "skybox", $"s{suffix}.vtf"), FormatTests.Vtf72(4, 1, false, 1));
        }
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, [temp.Root]);
        var sources = new Dictionary<string, string>();
        var missing = new List<string>();

        var sky = SkyExport.Export("s", assets, (file, source, _, _, _) => sources[file] = source, missing);

        Assert.Equal("materials/skybox/srt.vtf", sources[sky["SkyboxLf"]]);
        Assert.Equal("materials/skybox/sbk.vtf", sources[sky["SkyboxFt"]]);
        Assert.Equal(5, sky.Count);
        Assert.Contains(missing, m => m.Contains("sdn.vmt"));
    }

    [Fact]
    public void DecalsSitOnTheSurfaceBesideThem()
    {
        using var temp = new TempDir();
        temp.Write("materials/d/sign.vmt", "LightmappedGeneric { \"$basetexture\" \"d/sign\" \"$decalscale\" \"0.5\" }");
        File.WriteAllBytes(temp.At("materials", "d", "sign.vtf"), FormatTests.Vtf72(64, 1, false, 1));
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, [temp.Root]);
        var wall = new BspFace([new(0, -100, -100), new(0, 100, -100), new(0, 100, 100), new(0, -100, 100)],
            [(0, 0), (0, 0), (0, 0), (0, 0)], new Vec3(1, 0, 0), "wall", default, null);
        var decal = new MapEntity([KeyValuePair.Create("classname", "infodecal"), KeyValuePair.Create("texture", "d/sign"),
            KeyValuePair.Create("origin", "2 0 0")]);
        var unplaced = new List<string>();

        var face = Assert.Single(DecalExport.Faces([decal], [wall], assets, unplaced));

        Assert.All(face.Vertices, v => Assert.Equal(Bsp.DetailLift, v.X, 6));
        Assert.Equal(32, face.Vertices.Max(v => v.Y) - face.Vertices.Min(v => v.Y), 6);
        Assert.Equal(16, face.Vertices[0].Z, 6);
        Assert.Empty(unplaced);
    }
}
