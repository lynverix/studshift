using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Imaging;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class VisualTests
{
    [Fact]
    public void BakedLightGivesItsColourButNotItsBrightness()
    {
        Assert.Equal([1, 1, 1], VisualExport.Tint(default));
        Assert.Equal([0.84, 0.96, 1], VisualExport.Tint(new(0.088, 0.128, 0.136)));
        Assert.Equal(VisualExport.Tint(new(1, 0.5, 0.5)), VisualExport.Tint(new(0.02, 0.01, 0.01)));
    }

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        write(new BinaryWriter(stream));
        return stream.ToArray();
    }

    /// <summary>One 128 x 64 floor per flag value, facing up, with a 64-unit texture offset by 16.</summary>
    private static byte[] FloorBsp(byte[] pakfile, params (int Flags, short Displacement)[] floors) => FloorBsp(pakfile, 0, floors);

    private static byte[] FloorBsp(byte[] pakfile, byte side, params (int Flags, short Displacement)[] floors) => FloorBsp(pakfile, side, null, floors);

    private static byte[] FloorBsp(byte[] pakfile, byte side, Func<int, float>? alpha, params (int Flags, short Displacement)[] floors)
    {
        var lumps = new Dictionary<int, byte[]>
        {
            [0] = Encoding.UTF8.GetBytes("{\n\"classname\" \"worldspawn\"\n}\n\0"),
            [1] = Bytes(w => { w.Write(0f); w.Write(0f); w.Write(1f); w.Write(0f); w.Write(2); }),
            [2] = Bytes(w => { foreach (var v in new[] { 0, 0, 0, 0, 64, 64, 64, 64 }) w.Write(v); }),
            // Clockwise seen from above, as VBSP stores them.
            [3] = Bytes(w => { foreach (var v in new float[] { 0, 0, 0, 0, 64, 0, 128, 64, 0, 128, 0, 0 }) w.Write(v); }),
            [6] = Bytes(w =>
            {
                foreach (var (flags, _) in floors)
                {
                    foreach (var v in new float[] { 1, 0, 0, 16, 0, -1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }) w.Write(v);
                    w.Write(flags);
                    w.Write(0);
                }
            }),
            [7] = Bytes(w =>
            {
                for (var i = 0; i < floors.Length; i++)
                {
                    w.Write((ushort)0); w.Write(side); w.Write((byte)0); w.Write(0); w.Write((short)4);
                    w.Write((short)i); w.Write(floors[i].Displacement);
                    w.Write(new byte[42]);
                }
            }),
            [12] = Bytes(w => { foreach (var v in new ushort[] { 0, 1, 1, 2, 2, 3, 3, 0 }) w.Write(v); }),
            [13] = Bytes(w => { foreach (var v in new[] { 0, 1, 2, 3 }) w.Write(v); }),
            [14] = Bytes(w => { w.Write(new byte[40]); w.Write(0); w.Write(floors.Length); }),
            // A power 2 displacement starting at the second corner; only the middle point is raised.
            [26] = Bytes(w => { w.Write(0f); w.Write(64f); w.Write(0f); w.Write(0); w.Write(0); w.Write(2); w.Write(new byte[152]); }),
            [33] = Bytes(w =>
            {
                for (var i = 0; i < 25; i++) { w.Write(0f); w.Write(0f); w.Write(1f); w.Write(i == 12 ? 32f : 0f); w.Write(alpha?.Invoke(i) ?? 0f); }
            }),
            [40] = pakfile,
            [43] = "test/floor\0"u8.ToArray(),
            [44] = new byte[4],
        };
        var header = 8 + 64 * 16 + 4;
        var body = new MemoryStream();
        var bsp = Bytes(w =>
        {
            w.Write("VBSP"u8);
            w.Write(20);
            for (var i = 0; i < 64; i++)
            {
                var data = lumps.GetValueOrDefault(i) ?? [];
                w.Write(header + (int)body.Length);
                w.Write(data.Length);
                w.Write(0L);
                body.Write(data);
            }
            w.Write(0);
            w.Write(body.ToArray());
        });
        return bsp;
    }

    private static byte[] Zip(params (string Name, byte[] Data)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, data) in files)
                using (var entry = zip.CreateEntry(name).Open())
                    entry.Write(data);
        return stream.ToArray();
    }

    private static byte[] Pak() => Zip(
        ("materials/test/floor.vmt", "LightmappedGeneric { \"$basetexture\" \"test/floor\" }"u8.ToArray()),
        ("materials/test/floor.vtf", FormatTests.Vtf72(64, 1, false, 1)),
        ("materials/decals/sign.vtf", FormatTests.Vtf72(16, 1, false, 1)));

    private static VisualReport Export(TempDir temp, string folder, string? replacements = null)
    {
        var pak = Pak();
        var faces = Bsp.Parse(FloorBsp(pak, (0, -1), (0x80, -1))).Faces(out var displacements);
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, pak);
        return VisualExport.Export("m", faces, displacements, assets, pak, new CoordinateTransform(1.0 / 16),
            OutputDirectory.Open(temp.At(folder)), replacements is null ? null : [replacements]);
    }

    [Fact]
    public void FacesCarryHammerAlignmentAndSkipWhatIsNotDrawn()
    {
        var faces = Bsp.Parse(FloorBsp([], (0, -1), (0x80, -1), (0x4, -1))).Faces(out _);
        var face = Assert.Single(faces);
        Assert.Equal("test/floor", face.Material);
        Assert.Equal(new Vec3(0, 0, 1), face.Normal);
        // u = (x + 16) / 64, v = -y / 64
        Assert.Equal([(0.25, 0), (0.25, -1), (2.25, -1), (2.25, 0)], face.Uvs);
    }

    [Fact]
    public void DisplacementsBecomeSmoothTrianglesFacingTheSameWay()
    {
        var faces = Bsp.Parse(FloorBsp([], (0, 0))).Faces(out var displacements);
        Assert.Equal(1, displacements);
        Assert.Equal(32, faces.Count);
        Assert.Equal(32, Bsp.Parse(FloorBsp([], (0, 0))).ToMapModel("m").Terrain.Count);
        Assert.All(faces, f => Assert.True(f.Normal.Z > 0 && f.Normals!.All(n => n.Z > 0)));
        var points = faces.SelectMany(f => f.Vertices.Zip(f.Uvs)).ToList();
        var peak = points.First(p => p.First.Z > 0);
        Assert.Equal(new Vec3(64, 32, 32), peak.First);
        Assert.Equal((1.25, -0.5), peak.Second);
        Assert.Equal((0, 128, 0, 64), (points.Min(p => p.First.X), points.Max(p => p.First.X), points.Min(p => p.First.Y), points.Max(p => p.First.Y)));
    }

    [Fact]
    public void BackSideFacesUseTheirPlaneAsStored()
    {
        // VBSP already stores the plane facing the way the face does; "side" only says it is the odd one of a pair.
        var face = Assert.Single(Bsp.Parse(FloorBsp([], 1, (0, -1))).Faces(out _));
        Assert.Equal(new Vec3(0, 0, 1), face.Normal);
    }

    [Fact]
    public void GltfTrianglesFaceUpWithTiledUvsAndExternalTextures()
    {
        using var temp = new TempDir();
        var report = Export(temp, "out");
        Assert.Equal(1, report.Surfaces);
        Assert.Equal(2, report.Triangles);
        Assert.Equal([8.0, 0, 4], Assert.Single(report.Meshes).Size);

        using var gltf = JsonDocument.Parse(File.ReadAllText(temp.At("out", "m.gltf")));
        var root = gltf.RootElement;
        Assert.Equal("textures/test/floor.png", root.GetProperty("images")[0].GetProperty("uri").GetString());
        var bin = File.ReadAllBytes(temp.At("out", "m.bin"));
        float[] Floats(int accessor, int count)
        {
            var view = root.GetProperty("bufferViews")[root.GetProperty("accessors")[accessor].GetProperty("bufferView").GetInt32()];
            var at = view.GetProperty("byteOffset").GetInt32();
            return [.. Enumerable.Range(0, count).Select(i => BitConverter.ToSingle(bin, at + i * 4))];
        }
        var primitive = root.GetProperty("meshes")[0].GetProperty("primitives")[0];
        var p = Floats(primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32(), 12);
        var indexView = root.GetProperty("bufferViews")[3];
        var indices = Enumerable.Range(0, 6).Select(i => BitConverter.ToInt32(bin, indexView.GetProperty("byteOffset").GetInt32() + i * 4)).ToList();
        for (var t = 0; t < 6; t += 3)
        {
            Vec3 P(int i) => new(p[indices[i] * 3], p[indices[i] * 3 + 1], p[indices[i] * 3 + 2]);
            Assert.True((P(t + 1) - P(t)).Cross(P(t + 2) - P(t)).Y > 0, "counter-clockwise seen from above");
        }
        var uv = Floats(primitive.GetProperty("attributes").GetProperty("TEXCOORD_0").GetInt32(), 8);
        Assert.Equal(0.25f, uv.Where((_, i) => i % 2 == 0).Min());
        Assert.Equal(0f, uv.Where((_, i) => i % 2 == 1).Min());
    }

    [Fact]
    public void EveryPackedTextureIsListedAndCanBeReplaced()
    {
        using var temp = new TempDir();
        var replacement = temp.Write("replace/decals/sign.png", "my image");
        var report = Export(temp, "out", temp.At("replace"));

        Assert.Equal(["textures/decals/sign.png", "textures/test/floor.png"], report.Textures.Select(t => t.File));
        Assert.True(report.Textures[0].Replaced);
        Assert.Equal(0, report.Textures[0].Surfaces);
        Assert.Equal(File.ReadAllBytes(replacement), File.ReadAllBytes(temp.At("out", "textures", "decals", "sign.png")));
        Assert.Equal(1, report.Textures[1].Surfaces);
        Assert.Contains("textures/decals/sign.png", File.ReadAllText(temp.At("out", "textures.html")));
    }

    // Studio's SurfaceAppearance, which a tinted part needs, ignores vertex colours, so the tint goes into them.
    [Fact]
    public void WithBakedLightAMaterialsTintIsPartOfTheVertexColours()
    {
        using var temp = new TempDir();
        var pak = Zip(("materials/test/floor.vmt", "LightmappedGeneric { \"$basetexture\" \"test/floor\" \"$color\" \"[0.5 0.25 1]\" }"u8.ToArray()),
            ("materials/test/floor.vtf", FormatTests.Vtf72(64, 1, false, 1)));
        var faces = Bsp.Parse(FloorBsp(pak, (0, -1))).Faces(out var displacements);
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, pak);

        var report = VisualExport.Export("m", faces, displacements, assets, pak, new CoordinateTransform(1.0 / 16), OutputDirectory.Open(temp.At("out")), baked: true);

        Assert.Equal([1, 1, 1], Assert.Single(report.Meshes).Color);
        using var gltf = JsonDocument.Parse(File.ReadAllText(temp.At("out", "m.gltf")));
        var root = gltf.RootElement;
        var colours = root.GetProperty("meshes")[0].GetProperty("primitives")[0].GetProperty("attributes").GetProperty("COLOR_0").GetInt32();
        var view = root.GetProperty("bufferViews")[root.GetProperty("accessors")[colours].GetProperty("bufferView").GetInt32()];
        var bin = File.ReadAllBytes(temp.At("out", "m.bin"));
        var first = Enumerable.Range(0, 3).Select(i => BitConverter.ToSingle(bin, view.GetProperty("byteOffset").GetInt32() + i * 4));
        Assert.Equal([0.5f, 0.25f, 1f], first);
    }

    [Fact]
    public void RefractGlassBecomesATintedSeeThroughTexture()
    {
        using var temp = new TempDir();
        var pak = Zip(("materials/test/floor.vmt", "Refract { \"$normalmap\" \"test/n\" \"$refracttint\" \"[.6 .8 1]\" }"u8.ToArray()));
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, pak);
        var report = VisualExport.Export("m", Bsp.Parse(FloorBsp(pak, (0, -1))).Faces(out _), 0, assets, pak,
            new CoordinateTransform(1.0 / 16), OutputDirectory.Open(temp.At("out")));

        Assert.Empty(report.Missing);
        var texture = Assert.Single(report.Textures);
        var (_, _, rgba) = Images.ReadPng(File.ReadAllBytes(temp.At("out", texture.File)));
        Assert.Equal([153, 204, 255, 64], rgba[..4]);
        Assert.Contains("\"alphaMode\":\"BLEND\"", File.ReadAllText(temp.At("out", "m.gltf")));
    }

    [Fact]
    public void TheSkyboxGoesUnderTheGroundOfEachRoomItRunsThrough()
    {
        using var temp = new TempDir();
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, Pak());
        BspFace Floor(double from, double z) => new([new(from, 0, z), new(from, 64, z), new(from + 64, 64, z), new(from + 64, 0, z)],
            [(0, 0), (0, 1), (1, 1), (1, 0)], new Vec3(0, 0, 1), "test/floor", default, null);
        // Room 0 is at x below 500 and room 1 above it. The scenery runs over both, between their floors.
        var rooms = new SkyRoomTree([[1, 0, 0, 500, -2, -1]], 2);
        var report = VisualExport.Export("m", [Floor(0, 0), Floor(1000, 320)], 0, assets, Pak(), new CoordinateTransform(1.0 / 16),
            OutputDirectory.Open(temp.At("out")), rooms: rooms,
            scenery: [new([new(-2000, -2000, 160), new(-2000, 2000, 160), new(2000, 2000, 160), new(2000, -2000, 160)],
                [(0, 0), (0, 1), (1, 1), (1, 0)], new Vec3(0, 0, 1), "test/floor", default, null)]);

        // Room 0's floor is below the scenery and nothing of the room reaches it. Room 1's floor is above it.
        Assert.Equal([0.0, 0.0], report.RoomDrops!);
        var deep = VisualExport.Export("m", [Floor(0, 0), Floor(0, 320), Floor(1000, 320)], 0, assets, Pak(), new CoordinateTransform(1.0 / 16),
            OutputDirectory.Open(temp.At("deep")), rooms: rooms,
            scenery: [new([new(-2000, -2000, 160), new(-2000, 2000, 160), new(2000, 2000, 160), new(2000, -2000, 160)],
                [(0, 0), (0, 1), (1, 1), (1, 0)], new Vec3(0, 0, 1), "test/floor", default, null)]);
        // The scenery at 10 studs is between room 0's floors, so it goes 8 studs under the lower one.
        Assert.Equal([-18.0, 0.0], deep.RoomDrops!);
        // The same plane in studs: x = 500 units.
        Assert.Equal([1, 0, 0, 31.25, -2, -1], Assert.Single(deep.RoomTree!));
    }

    private static byte[] BlendPak() => Zip(
        ("materials/test/floor.vmt", "WorldVertexTransition { \"$basetexture\" \"test/floor\" \"$basetexture2\" \"test/other\" }"u8.ToArray()),
        ("materials/test/floor.vtf", FormatTests.Vtf72(64, 1, false, 1)),
        ("materials/test/other.vtf", FormatTests.Vtf72(16, 1, false, 1)));

    /// <summary>A displacement whose blend rises evenly across it, with a red and a blue picture to blend.</summary>
    private static (VisualReport Report, string Output) Blended(TempDir temp, Func<int, float> alpha, int steps = 4, bool shared = false)
    {
        foreach (var (name, pixel) in new[] { ("floor", new byte[] { 255, 0, 0, 255 }), ("other", [0, 0, 255, 255]) })
        {
            Directory.CreateDirectory(temp.At("replace", "test"));
            File.WriteAllBytes(temp.At("replace", "test", name + ".png"), Png.Encode(2, 2, [.. pixel, .. pixel, .. pixel, .. pixel]));
        }
        var pak = BlendPak();
        var faces = Bsp.Parse(FloorBsp(pak, 0, alpha, (0, 0))).Faces(out var displacements);
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, pak);
        return (VisualExport.Export("m", faces, displacements, assets, pak, new CoordinateTransform(1.0 / 16),
            OutputDirectory.Open(temp.At("out")), [temp.At("replace")], blendSteps: steps, sharedBlend: shared), temp.At("out"));
    }

    [Fact]
    public void TerrainBlendsBetweenItsTwoPicturesInSteps()
    {
        using var temp = new TempDir();
        var (report, output) = Blended(temp, i => i % 5 * 63.75f);

        Assert.Equal(5, report.Meshes.Count);
        Assert.Equal(5, report.Meshes.Select(m => m.Texture).Distinct().Count());
        // Cut along the blend's own contour lines: an eighth, three quarters, and an eighth of the way across.
        var widths = report.Meshes.Select(m => Math.Round(Math.Min(m.Size[0], m.Size[2]), 3)).ToList();
        Assert.Equal([0.5, 1, 1, 1, 0.5], widths);
        var colours = report.Meshes.Select(m => Images.ReadPng(File.ReadAllBytes(Path.Combine(output, m.Texture!))).Rgba[..4]).ToList();
        Assert.Equal([[255, 0, 0, 255], [191, 0, 64, 255], [128, 0, 128, 255], [64, 0, 191, 255], [0, 0, 255, 255]], colours);
        Assert.DoesNotContain(report.NotApplied!, n => n.Contains("$basetexture2"));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    public void MoreStepsMakeMorePicturesUnlessTheyShareOne(int steps)
    {
        using var separate = new TempDir();
        using var together = new TempDir();
        var (apart, _) = Blended(separate, i => i % 5 * 63.75f, steps);
        var (shared, output) = Blended(together, i => i % 5 * 63.75f, steps, shared: true);

        Assert.Equal(steps + 1, apart.Meshes.Select(m => m.Texture).Distinct().Count());
        // The two pictures on their own, and one with everything in between.
        Assert.Equal(3, shared.Meshes.Count);
        var file = Assert.Single(shared.Meshes, m => m.Texture!.EndsWith($".blendshared{steps}.png")).Texture!;
        var picture = Images.ReadPng(File.ReadAllBytes(Path.Combine(output, file)));
        for (var level = 1; level < steps; level++)
        {
            var (u, v) = TextureBlend.Shared(level, steps, 0.5, 0.5);
            var at = ((int)(v * picture.Height) * picture.Width + (int)(u * picture.Width)) * 4;
            Assert.Equal((byte)Math.Round(255.0 * level / steps), picture.Rgba[at + 2]);
        }
        Assert.True(shared.SharedBlend);
        Assert.Equal(steps, shared.BlendSteps);
    }

    [Fact]
    public void TerrainWithoutAnyBlendKeepsItsFirstPictureOnly()
    {
        using var temp = new TempDir();
        var (report, _) = Blended(temp, _ => 0);

        Assert.Equal("textures/test/floor.png", Assert.Single(report.Meshes).Texture);
        Assert.Equal(32, report.Triangles);
    }

    [Fact]
    public void LeavingOutAPictureAlsoLeavesOutTheBlendsMadeFromIt()
    {
        using var temp = new TempDir();
        var (report, output) = Blended(temp, i => i % 5 * 63.75f);

        var plan = MapUpload.Plan(output, report, "m", false, ["textures/test/other.png"]);

        Assert.Equal(["textures/test/floor.png"], plan.Textures.Keys);
    }

    [Fact]
    public void ABlendPictureDecidesWhereOneTextureBreaksIntoTheOther()
    {
        byte[] red = [255, 0, 0, 255], blue = [0, 0, 255, 255];
        // Green is where the change happens and red how soft it is.
        Assert.Equal(blue, TextureBlend.Mix((1, 1, red), (1, 1, blue), 0.5, (1, 1, [0, 64, 0, 255])));
        Assert.Equal(red, TextureBlend.Mix((1, 1, red), (1, 1, blue), 0.5, (1, 1, [0, 192, 0, 255])));
        Assert.Equal([128, 0, 128, 255], TextureBlend.Mix((1, 1, red), (1, 1, blue), 0.5, (1, 1, [255, 128, 0, 255])));
    }

    [Fact]
    public void TextureNamesFromTheMapCannotLeaveTheOutputDirectory()
    {
        using var temp = new TempDir();
        var pak = Zip(("materials/../../../evil.vtf", FormatTests.Vtf72(16, 1, false, 1)));
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, pak);
        Assert.Throws<IOException>(() => VisualExport.Export("m", [], 0, assets, pak,
            new CoordinateTransform(1.0 / 16), OutputDirectory.Open(temp.At("out"))));
        Assert.False(File.Exists(temp.At("evil.png")));
    }
}
