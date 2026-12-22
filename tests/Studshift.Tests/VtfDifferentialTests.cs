using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Xunit.Abstractions;

namespace Studshift.Tests;

/// <summary>Compares Studshift's decoder with VTFCmd (VTFLib) pixel by pixel.</summary>
public class VtfDifferentialTests(ITestOutputHelper log)
{
    [VtfCmdFact]
    public void GeneratedFormatsMatchVtfCmd()
    {
        using var temp = new TempDir();
        var tga = temp.Write("gradient.tga", Images.GradientTga(32, 16));
        var failures = new List<string>();
        foreach (var format in new[]
        {
            "rgba8888", "abgr8888", "rgb888", "bgr888", "argb8888", "bgra8888", "bgrx8888", "rgb565", "bgr565",
            "bgrx5551", "bgra5551", "bgra4444", "i8", "ia88", "a8", "uv88", "uvwq8888", "uvlx8888",
            "rgb888_bluescreen", "bgr888_bluescreen", "dxt1", "dxt1_onebitalpha", "dxt3", "dxt5",
        })
        {
            var folder = temp.At("in", format);
            Directory.CreateDirectory(folder);
            Env.Run(Env.VtfCmd!, "-file", tga, "-output", folder, "-format", format, "-alphaformat", format, "-silent");
            var vtf = Path.Combine(folder, "gradient.vtf");
            if (!File.Exists(vtf))
            {
                log.WriteLine($"{format}: VTFCmd could not create it");
                continue;
            }
            var oracle = temp.At("oracle", format);
            Directory.CreateDirectory(oracle);
            Env.Run(Env.VtfCmd!, "-file", vtf, "-output", oracle, "-exportformat", "png", "-silent");
            var png = Path.Combine(oracle, "gradient.png");
            if (!File.Exists(png))
            {
                log.WriteLine($"{format}: VTFCmd could not export it");
                continue;
            }
            Compare(format, Vtf.Parse(File.ReadAllBytes(vtf)).DecodeRgba(), png, failures);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [CssFact]
    public void StockAnimatedCubemapAndNormalTexturesMatchVtfCmd()
    {
        if (Env.VtfCmd is null) return;
        using var temp = new TempDir();
        using var assets = AssetFileSystem.ForCounterStrikeSource(Env.Css);
        var wanted = new Dictionary<string, Func<Vtf, bool>>
        {
            ["animated"] = v => v.Frames > 1 && v.Faces == 1,
            ["cubemap"] = v => v.Faces > 1 && !v.IsHdr,
            ["normal"] = v => v.Flags.HasFlag(VtfFlags.Normal) && v.Width != v.Height,
            ["alpha"] = v => v.Format == VtfFormat.DXT5,
        };
        var failures = new List<string>();
        var vpk = Vpk.Open(Path.Combine(Env.Css!, "hl2", "hl2_textures_dir.vpk"));
        foreach (var entry in vpk.Entries.Values.Where(e => e.Path.EndsWith(".vtf")).OrderBy(e => e.Path))
        {
            if (wanted.Count == 0) break;
            var data = vpk.Read(entry);
            var vtf = Vtf.Parse(data);
            var kind = wanted.FirstOrDefault(w => w.Value(vtf)).Key;
            if (kind is null || vtf.Width > 256) continue;
            wanted.Remove(kind);

            var file = temp.Write($"{kind}/t.vtf", data);
            var oracle = temp.At(kind, "png");
            Directory.CreateDirectory(oracle);
            Env.Run(Env.VtfCmd!, "-file", file, "-output", oracle, "-exportformat", "png", "-silent");
            var outputs = Directory.GetFiles(oracle, "*.png");
            log.WriteLine($"{kind}: {entry.Path} {vtf.Format} frames={vtf.Frames} faces={vtf.Faces}; VTFCmd wrote {outputs.Length} file(s)");
            if (outputs.Length == 0) failures.Add($"{kind}: VTFCmd wrote nothing");
            else Compare($"{kind} ({entry.Path})", vtf.DecodeRgba(), outputs.Order().First(), failures);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
        Assert.True(wanted.Count == 0, "no stock sample for: " + string.Join(", ", wanted.Keys));
    }

    private void Compare(string name, byte[] mine, string oraclePng, List<string> failures)
    {
        var (_, _, theirs) = Images.ReadPng(File.ReadAllBytes(oraclePng));
        if (theirs.Length != mine.Length)
        {
            failures.Add($"{name}: size differs");
            return;
        }
        var max = new int[4];
        for (var i = 0; i < mine.Length; i++) max[i % 4] = Math.Max(max[i % 4], Math.Abs(mine[i] - theirs[i]));
        log.WriteLine($"{name}: max difference RGBA {string.Join(',', max)}");
        // 5 and 6 bit channels may be expanded with different rounding.
        if (max.Max() > 1) failures.Add($"{name}: RGBA {string.Join(',', max)}");
    }
}
