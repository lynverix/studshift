using System.Text;
using System.Text.Json;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;
using Xunit.Abstractions;

namespace Studshift.Tests;

public class PropVisualTests(ITestOutputHelper log)
{
    private static byte[] Block(int size, Action<BinaryWriter> write)
    {
        var data = new byte[size];
        write(new BinaryWriter(new MemoryStream(data)));
        return data;
    }

    private static void At(BinaryWriter w, int position, params int[] values)
    {
        w.BaseStream.Position = position;
        foreach (var v in values) w.Write(v);
    }

    private static void Text(BinaryWriter w, int position, string text)
    {
        w.BaseStream.Position = position;
        w.Write(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>One triangle in the XY plane with a second skin. The fixup table swaps two vertex runs.</summary>
    private static (byte[] Mdl, byte[] Vvd, byte[] Vtx) Triangle()
    {
        var mdl = Block(800, w =>
        {
            Text(w, 0, "IDST");
            At(w, 4, 48, 7);
            At(w, 204, 2, 240, 1, 370, 1, 2, 374, 1, 400); // textures, directories, skins, body parts
            At(w, 240, 128); // name of texture 0, relative to its record
            At(w, 304, 74);  // name of texture 1
            Text(w, 368, "a");
            At(w, 370, 390); // directory string
            w.BaseStream.Position = 374; w.Write((short)0); w.Write((short)1);
            Text(w, 378, "b");
            Text(w, 390, "test/");
            At(w, 400, 0, 1, 0, 16);  // body part, its model at 416
            At(w, 416 + 72, 1, 148, 3, 0); // one mesh at 564
            At(w, 564, 0, 0, 3, 0);
        });
        var vvd = Block(64 + 3 * 48, w =>
        {
            Text(w, 0, "IDSV");
            At(w, 4, 4, 7, 1, 3);
            At(w, 48, 2, 208, 64, 0);
            var points = new float[][] { [0, 8, 0], [0, 0, 0], [16, 0, 0] };
            for (var i = 0; i < 3; i++)
            {
                w.BaseStream.Position = 64 + i * 48 + 16;
                foreach (var v in points[i]) w.Write(v);
                foreach (var v in new float[] { 0, 0, 1, points[i][0] / 16, points[i][1] / 8 }) w.Write(v);
            }
        });
        // Room for the fixups after the vertices: vertex 0 of the result is stored second.
        Array.Resize(ref vvd, 208 + 24);
        var fix = new BinaryWriter(new MemoryStream(vvd));
        At(fix, 208, 0, 1, 2, 0, 0, 1);
        var vtx = Block(200, w =>
        {
            At(w, 0, 7);
            At(w, 16, 7, 1, 0, 1, 36);
            At(w, 36, 1, 8);  // body part -> model at 44
            At(w, 44, 1, 8);  // model -> detail level at 52
            At(w, 52, 1, 12); // level -> mesh at 64
            At(w, 64, 1, 9);  // mesh -> strip group at 73
            At(w, 73, 3, 25, 3, 52);
            // Clockwise seen from +Z: (0,0) (0,8) (16,0) after the fixups.
            for (var i = 0; i < 3; i++)
            {
                w.BaseStream.Position = 98 + i * 9 + 4;
                w.Write((ushort)i);
            }
            w.BaseStream.Position = 125;
            foreach (var i in new ushort[] { 0, 2, 1 }) w.Write(i);
        });
        return (mdl, vvd, vtx);
    }

    [Fact]
    public void ModelTrianglesFollowFixupsAndSkins()
    {
        var (mdl, vvd, vtx) = Triangle();
        var model = Mdl.Parse(mdl, vvd, vtx);

        var mesh = Assert.Single(model.Meshes);
        Assert.Equal([new Vec3(0, 0, 0), new Vec3(0, 8, 0), new Vec3(16, 0, 0)], mesh.Indices.Select(i => model.Vertices[i].Position));
        Assert.Equal("test/a", model.Materials(mesh.Material, 0).First());
        Assert.Equal("test/b", model.Materials(mesh.Material, 1).First());
        Assert.Equal("test/a", model.Materials(mesh.Material, 9).First());
    }

    [Fact]
    public void DamagedModelsAreRefused()
    {
        var (mdl, vvd, vtx) = Triangle();
        Assert.Throws<InvalidDataException>(() => Mdl.Parse(mdl[..300], vvd, vtx));
        Assert.Throws<InvalidDataException>(() => Mdl.Parse(mdl, vvd[..80], vtx));
        vtx[16] = 9;
        Assert.Throws<InvalidDataException>(() => Mdl.Parse(mdl, vvd, vtx));
    }

    [Theory]
    [InlineData(0, 90, 0)]
    [InlineData(30, 45, 10)]
    public void PlacementAgreesWithRotatingInSourceSpace(double pitch, double yaw, double roll)
    {
        var transform = new CoordinateTransform(1.0 / 16);
        var prop = new BspProp("m", new Vec3(100, 200, 300), new Vec3(pitch, yaw, roll), 0);
        var center = new Vec3(16, 32, 48);
        var local = new Vec3(8, -4, 2);
        var c = VisualExport.Placement(prop, transform.Point(center), transform);

        // Where Roblox puts a vertex: the part's CFrame applied to the vertex's offset from the mesh centre.
        var p = transform.Point(local);
        var got = new Vec3(c[0] + c[3] * p.X + c[4] * p.Y + c[5] * p.Z, c[1] + c[6] * p.X + c[7] * p.Y + c[8] * p.Z,
            c[2] + c[9] * p.X + c[10] * p.Y + c[11] * p.Z);
        var expected = transform.Point(prop.Origin + PropCollision.Rotate(center + local, prop.Angles));
        Assert.True((got - expected).Length < 1e-9);
    }

    [Fact]
    public void EachModelIsStoredOnceWithEveryPlaceItStands()
    {
        using var temp = new TempDir();
        var face = new BspFace([new(0, 0, 0), new(0, 16, 0), new(32, 0, 0)], [(0, 0), (0, 1), (1, 0)], new Vec3(0, 0, 1),
            "test/none", new Vec3(0.5, 0.5, 0.5), null);
        var places = new[] { new BspProp("m", new(160, 0, 0), default, 0), new BspProp("m", new(0, 0, 320), new(0, 90, 0), 0) };
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, null);
        var report = VisualExport.Export("m", [], 0, assets, null, new CoordinateTransform(1.0 / 16),
            OutputDirectory.Open(temp.At("out")), props: [new PropModel("m", [face], places)]);

        var mesh = Assert.Single(report.Meshes);
        Assert.Equal([2.0, 0, 1], mesh.Size);
        Assert.Equal([1.0, 0, -0.5], mesh.Center);
        Assert.Equal(2, mesh.Places!.Count);
        Assert.Equal([11.0, 0, -0.5], mesh.Places[0][..3]);
        using var gltf = JsonDocument.Parse(File.ReadAllText(temp.At("out", "m.gltf")));
        Assert.Equal(2, gltf.RootElement.GetProperty("nodes").GetArrayLength());
        var bounds = gltf.RootElement.GetProperty("accessors")[0];
        Assert.Equal([-1.0, 0, -0.5], bounds.GetProperty("min").EnumerateArray().Select(v => v.GetDouble()));
    }

    [SurfMapFact]
    public void EverySurfMapPropLoadsAndMatchesItsCollisionHull()
    {
        var bsp = Bsp.Parse(File.ReadAllBytes(SurfMapFactAttribute.Map!));
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, null, bsp.Pakfile);
        var missing = new List<string>();
        var props = bsp.Props();
        var models = PropVisuals.Load(props, assets, missing);

        Assert.Empty(missing);
        Assert.Equal(props.Count, models.Sum(m => m.Places.Count));
        foreach (var model in models)
        {
            Assert.NotEmpty(model.Faces);
            if (assets.TryRead(Path.ChangeExtension(model.Name, ".phy")) is not { } phy) continue;
            var hull = Phy.Parse(phy.Data).SelectMany(piece => BrushBuilder.Build(piece)!).SelectMany(p => p.Vertices).ToList();
            var points = model.Faces.SelectMany(f => f.Vertices).ToList();
            double Gap(Func<Vec3, double> axis) => Math.Max(Math.Abs(points.Min(axis) - hull.Min(axis)), Math.Abs(points.Max(axis) - hull.Max(axis)));
            log.WriteLine($"{model.Name}: size {points.Max(p => p.X) - points.Min(p => p.X):F0} {points.Max(p => p.Y) - points.Min(p => p.Y):F0} "
                + $"{points.Max(p => p.Z) - points.Min(p => p.Z):F0}, model x {points.Min(p => p.X):F0}..{points.Max(p => p.X):F0} hull x {hull.Min(p => p.X):F0}..{hull.Max(p => p.X):F0}, box gap {Gap(p => p.X):F1} {Gap(p => p.Y):F1} {Gap(p => p.Z):F1}");
        }
    }
}
