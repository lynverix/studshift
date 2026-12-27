using System.Text;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class PropLightAndWaterTests
{
    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        write(new BinaryWriter(stream));
        return stream.ToArray();
    }

    /// <summary>Solid where x is below 0. The open leaf has one dim red sample, and a white lamp stands at (100, 0, 0).</summary>
    private static Bsp Map(float lampX = 100)
    {
        var lumps = new Dictionary<int, byte[]>
        {
            [0] = Encoding.UTF8.GetBytes("\0"),
            [1] = Bytes(w => { foreach (var v in new float[] { 1, 0, 0, 0 }) w.Write(v); w.Write(0); }),
            [5] = Bytes(w => { w.Write(0); w.Write(-1); w.Write(-2); w.Write(new byte[20]); }),
            [8] = new byte[4],
            [10] = Bytes(w =>
            {
                foreach (var solid in new[] { 0, 1 })
                {
                    w.Write(solid); w.Write((short)(solid == 1 ? -1 : 0)); w.Write((short)0);
                    foreach (var v in new[] { 0, 0, 0, 256, 256, 256 }) w.Write((short)v);
                    w.Write(new byte[12]);
                }
            }),
            [15] = Bytes(w =>
            {
                foreach (var v in new[] { lampX, 0, 0, 5000, 5000, 5000, 0, 0, 0 }) w.Write(v);
                w.Write(0); w.Write(1); w.Write(0);
                foreach (var v in new float[] { 0, 0, 0, 0, 0, 0, 1 }) w.Write(v);
                w.Write(0); w.Write(0); w.Write(0);
            }),
            [52] = Bytes(w => { w.Write((ushort)1); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); }),
            [56] = Bytes(w => { for (var i = 0; i < 6; i++) { w.Write((byte)128); w.Write((byte)0); w.Write((byte)0); w.Write((sbyte)-9); } w.Write(0); }),
        };
        var body = new MemoryStream();
        return Bsp.Parse(Bytes(w =>
        {
            w.Write("VBSP"u8);
            w.Write(20);
            for (var i = 0; i < 64; i++)
            {
                var data = lumps.GetValueOrDefault(i) ?? [];
                w.Write(1036 + (int)body.Length); w.Write(data.Length); w.Write(i == 10 ? 1 : 0); w.Write(0);
                body.Write(data);
            }
            w.Write(0);
            w.Write(body.ToArray());
        }));
    }

    [Fact]
    public void APropIsLitByItsLeafAndTheLampsThatReachIt()
    {
        var light = Map().ModelLight().At(new Vec3(50, 0, 0))!;
        var (towards, away) = (light(new Vec3(1, 0, 0)), light(new Vec3(-1, 0, 0)));
        Assert.Equal(0.25, away.X, 3);
        Assert.Equal(0, away.Y, 3);
        Assert.Equal(2.25, towards.X, 3);
        Assert.Equal(2, towards.Y, 3);
    }

    [Fact]
    public void ALampBehindAWallDoesNotReachAProp()
    {
        var light = Map(lampX: -100).ModelLight().At(new Vec3(50, 0, 0))!;
        Assert.Equal(0, light(new Vec3(-1, 0, 0)).Y, 6);
    }

    [Fact]
    public void APropMeasuredInsideAWallUsesTheOpenSpaceBesideIt() =>
        Assert.Equal(0.25, Map().ModelLight().At(new Vec3(-4, 0, 0))!(new Vec3(0, 0, 1)).X, 3);

    [Fact]
    public void CopiesShareLightOnlyWhereItIsAlike()
    {
        static Vec3[][] Grey(double v) => [[new Vec3(v, v, v)]];
        List<Vec3[][]?> lit = [Grey(0.2), Grey(0.9), Grey(0.22), null, Grey(0.5)];
        Assert.Equal([[0, 2, 3], [1], [4]], PropVisuals.Alike(lit, 0.15, 8));
        Assert.Equal([[0, 2, 4, 3], [1]], PropVisuals.Alike(lit, 0.15, 2));
    }

    private static RobloxInstance Water(bool terrain, string? className = null, double scale = 1.0 / 16)
    {
        var map = new MapModel { Name = "m" };
        map.Brushes.Add(Vmf.Parse(Fixtures.CubeVmf("water/blue"), "c").Brushes[0] with
        {
            Contents = className is null ? Contents.Water : Contents.Solid,
            Entity = className is null ? null : new MapEntity([KeyValuePair.Create("classname", className)]),
        });
        return CollisionExporter.Export(map, new CoordinateTransform(scale), m => m == "water/blue", terrainWater: terrain).Root;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("func_illusionary")]
    public void WaterBecomesTerrainOnlyWhenAsked(string? className)
    {
        var root = Water(terrain: true, className);
        Assert.Equal(TerrainWater.PartName, Assert.Single(root.Children.Single(c => c.Name == "Water").Children).Name);
        var script = root.Children.Single(c => c.Name == TerrainWater.ScriptName);
        Assert.Equal("Script", script.ClassName);
        Assert.Contains("v.Name == \"TerrainWater\"", script.Source);

        Assert.DoesNotContain(Water(terrain: false, className).Children, c => c.Name == TerrainWater.ScriptName);
    }

    [Fact]
    public void LargeWaterIsCutIntoPiecesThatFillTheSameSpace()
    {
        // 128 units at 10 studs each: 1,280 studs a side, so three pieces along each axis.
        var pieces = Water(terrain: true, scale: 10).Children.Single(c => c.Name == "Water").Children.Single().Children.Select(c => c.Part!).ToList();
        Assert.Equal(27, pieces.Count);
        Assert.All(pieces, p => Assert.True(Math.Max(p.Size.X, Math.Max(p.Size.Y, p.Size.Z)) <= 512));
        Assert.Equal(1280.0 * 1280 * 1280, pieces.Sum(p => p.Size.X * p.Size.Y * p.Size.Z), 0);
        Assert.Equal(640, pieces.SelectMany(p => p.Corners()).Max(c => c.X), 3);
        Assert.Equal(-640, pieces.SelectMany(p => p.Corners()).Min(c => c.Z), 3);
    }

    [Fact]
    public void CornerWedgesAreBoxedBecauseTheScriptCannotFillThem()
    {
        var corner = new RobloxPart(PartKind.CornerWedge, new Vec3(4, 4, 4), default, new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
        Assert.Equal(PartKind.Block, Assert.Single(TerrainWater.Fillable([corner], () => corner with { Kind = PartKind.Block })).Kind);
    }

    [Fact]
    public void UploadAcceptsTheSceneryFlagBeforeAnotherOption()
    {
        // The app passes it in the middle, where it used to be refused for having no value.
        var (_, output) = Env.Cli("upload", "--no-scenery", "--visuals", "nowhere", "--output", "nowhere");
        Assert.DoesNotContain("needs a value", output);
    }
}
