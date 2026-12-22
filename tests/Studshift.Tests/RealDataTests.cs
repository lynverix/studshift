using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Tools;
using Xunit.Abstractions;

namespace Studshift.Tests;

public class RealDataTests(ITestOutputHelper log)
{
    [CssFact]
    public void AllStockMapsParse()
    {
        var maps = Directory.GetFiles(Path.Combine(Env.Css!, "cstrike", "maps"), "*.bsp");
        Assert.NotEmpty(maps);
        foreach (var file in maps)
        {
            var map = Bsp.Parse(File.ReadAllBytes(file)).ToMapModel("m");
            Assert.NotEmpty(map.Brushes);
            Assert.Contains(map.Entities, e => e.ClassName == "worldspawn");
        }
    }

    [CssFact]
    public void FlatFacesWindClockwiseAroundTheirNormal()
    {
        var faces = Bsp.Parse(File.ReadAllBytes(Env.Map("de_dust2"))).Faces(out _).Where(f => f.Normals is null).ToList();
        Assert.NotEmpty(faces);
        foreach (var face in faces)
        {
            var area = default(Core.Geometry.Vec3);
            for (var i = 0; i < face.Vertices.Count; i++) area += face.Vertices[i].Cross(face.Vertices[(i + 1) % face.Vertices.Count]);
            Assert.True(area.Dot(face.Normal) <= 1e-6, $"{face.Material} faces away from its winding");
        }
    }

    [CssFact]
    public void EveryStockTextureParsesAndDecodes()
    {
        var failures = new List<string>();
        var count = 0;
        foreach (var name in new[] { "cstrike/cstrike_pak_dir.vpk", "hl2/hl2_textures_dir.vpk" })
        {
            var vpk = Vpk.Open(Path.Combine(Env.Css!, name));
            foreach (var entry in vpk.Entries.Values.Where(e => e.Path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase)))
            {
                count++;
                try
                {
                    var vtf = Vtf.Parse(vpk.Read(entry));
                    vtf.DecodeRgba(vtf.Frames - 1, vtf.Faces - 1, mip: vtf.MipCount - 1);
                }
                catch (InvalidDataException e) { failures.Add($"{entry.Path}: {e.Message}"); }
            }
        }
        log.WriteLine($"{count} textures, {failures.Count} failures");
        failures.Take(20).ToList().ForEach(log.WriteLine);
        Assert.True(failures.Count == 0, $"{failures.Count}/{count}: {string.Join("; ", failures.Take(5))}");
    }

    [BspSourceFact]
    public async Task BspSourceReportsBadInputAndHonoursCancellation()
    {
        using var temp = new TempDir();
        var bad = temp.Write("bad.bsp", "garbage");
        await Assert.ThrowsAsync<BspSourceException>(() => BspSource.Locate().DecompileAsync(bad, temp.At("a", "x.vmf")));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BspSource.Locate().DecompileAsync(Env.Map("de_inferno"), temp.At("b", "x.vmf"), cancel: cancel.Token));
    }

    [CssFact]
    public void CliExitCodes()
    {
        Assert.Equal(0, Env.Cli("--help").Code);
        Assert.Equal(2, Env.Cli("nonsense").Code);
        Assert.Equal(2, Env.Cli("convert").Code);
        Assert.Equal(1, Env.Cli("textures", "info", "no-such-file.vtf").Code);
        var material = Env.Cli("material", "inspect", "de_dust/sitebwall01a");
        Assert.True(material.Code == 0, material.Output);
    }
}
