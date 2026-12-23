using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Tools;

namespace Studshift.Tests;

public class VmfTests
{
    [Fact]
    public void CubePlanesPointOutward()
    {
        var brush = Assert.Single(Vmf.Parse(Fixtures.CubeVmf(), "cube").Brushes);
        Assert.All(brush.Sides, s => Assert.Equal(64, s.Plane.Distance, 6));
        var faces = BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)]);
        Assert.NotNull(faces);
        Assert.Equal(6, faces.Count);
        Assert.All(faces.SelectMany(f => f.Vertices), v => Assert.Equal(64, Math.Abs(v.X), 6));
    }

    [Fact]
    public void SolidPropertyOfAPropIsNotABrush()
    {
        var map = Vmf.Parse("entity { \"classname\" \"prop_static\" \"solid\" \"6\" }", "p");
        Assert.Empty(map.Brushes);
        Assert.Single(map.Entities);
    }

    [CssFact]
    public void CliWritesBinaryModelsUnlessAskedForXml()
    {
        using var temp = new TempDir();
        var vmf = temp.Write("in/a.vmf", Fixtures.CubeVmf());
        Assert.Equal(0, Env.Cli("convert", vmf, "--output", temp.At("binary")).Code);
        var (code, output) = Env.Cli("convert", vmf, "--output", temp.At("xml"), "--xml");
        Assert.True(code == 0, output);
        Assert.True(File.Exists(temp.At("binary", "a.rbxm")));
        Assert.True(File.Exists(temp.At("xml", "a.rbxmx")));
    }

    [CssFact]
    public void CliEmptyExportFails()
    {
        using var temp = new TempDir();
        var vmf = temp.Write("in/empty.vmf", "world { \"classname\" \"worldspawn\" }");
        var (code, output) = Env.Cli("convert", vmf, "--output", temp.At("out"));
        Assert.True(code == 1 && output.Contains("0/0 brushes"), $"exit {code}: {output}");
        Assert.False(File.Exists(temp.At("out", "empty.rbxm")));
    }

    [BspSourceFact]
    public async Task DecompiledWorldMatchesCompiledBrushes()
    {
        using var temp = new TempDir();
        var vmfPath = temp.At("vmf", "de_dust2.vmf");
        await BspSource.Locate().DecompileAsync(Env.Map("de_dust2"), vmfPath);
        var vmf = Vmf.Parse(File.ReadAllText(vmfPath), "a");
        var bsp = Bsp.Parse(File.ReadAllBytes(Env.Map("de_dust2"))).ToMapModel("b");

        var invalid = vmf.Brushes.Count(b => Bounds(b) is null);
        Assert.True(invalid == 0, $"{invalid} of {vmf.Brushes.Count} VMF brushes could not be built");
        var compiled = bsp.Brushes.Select(Bounds).OfType<string>().ToHashSet();
        var matched = vmf.Brushes.Count(b => compiled.Contains(Bounds(b)!));
        Console.WriteLine($"VMF/BSP bounds match: {matched}/{vmf.Brushes.Count}");
        Assert.True(matched > vmf.Brushes.Count * 0.9, $"only {matched} of {vmf.Brushes.Count} match");
    }

    private static string? Bounds(MapBrush brush)
    {
        var v = BrushBuilder.Build([.. brush.Sides.Select(s => s.Plane)])?.SelectMany(f => f.Vertices).ToList();
        return v is null ? null : string.Join(' ', new[]
        {
            v.Min(p => p.X), v.Min(p => p.Y), v.Min(p => p.Z), v.Max(p => p.X), v.Max(p => p.Y), v.Max(p => p.Z),
        }.Select(d => Math.Round(d)));
    }
}
