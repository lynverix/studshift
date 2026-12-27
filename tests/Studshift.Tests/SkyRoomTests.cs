using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class SkyRoomTests
{
    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var stream = new MemoryStream();
        write(new BinaryWriter(stream));
        return stream.ToArray();
    }

    /// <summary>Two leaves on one side of x = 0 and a third, with a sky floor, on the other.</summary>
    private static Bsp Map(bool connected, int flags, string entities = "")
    {
        var lumps = new Dictionary<int, byte[]>
        {
            [0] = System.Text.Encoding.UTF8.GetBytes(entities + "\0"),
            [1] = Bytes(w => { foreach (var v in new float[] { 1, 0, 0, 0 }) w.Write(v); w.Write(0);
                foreach (var v in new float[] { 0, 0, 1, 0 }) w.Write(v); w.Write(2); }),
            [3] = Bytes(w => { foreach (var v in new float[] { 64, 64, 0, 64, 128, 0, 128, 128, 0, 128, 64, 0 }) w.Write(v); }),
            [4] = Bytes(w =>
            {
                w.Write(3);
                for (var c = 0; c < 3; c++) { w.Write(28 + c); w.Write(28 + c); }
                w.Write((byte)0b011); w.Write((byte)0b011); w.Write((byte)(connected ? 0b111 : 0b100));
            }),
            [5] = Bytes(w => { w.Write(0); w.Write(-3); w.Write(-1); w.Write(new byte[20]); }),
            [6] = Bytes(w => { w.Write(new byte[64]); w.Write(flags); w.Write(0); }),
            [7] = Bytes(w =>
            {
                w.Write((ushort)1); w.Write((ushort)0); w.Write(0); w.Write((short)4); w.Write((short)0); w.Write((short)-1);
                w.Write(new byte[42]);
            }),
            [10] = Bytes(w =>
            {
                foreach (var (cluster, low, high) in new[] { (0, -512, -256), (1, -256, 0), (2, 0, 256) })
                {
                    w.Write(0); w.Write((short)cluster); w.Write((short)(cluster == 2 ? 1 : 0));
                    foreach (var v in new[] { low, 0, 0, high, 256, 256 }) w.Write((short)v);
                    w.Write(new byte[12]);
                }
            }),
            [12] = Bytes(w => { foreach (var v in new ushort[] { 0, 1, 1, 2, 2, 3, 3, 0 }) w.Write(v); }),
            [13] = Bytes(w => { foreach (var v in new[] { 0, 1, 2, 3 }) w.Write(v); }),
            [14] = Bytes(w => { w.Write(new byte[40]); w.Write(0); w.Write(1); }),
        };
        var body = new MemoryStream();
        return Bsp.Parse(Bytes(w =>
        {
            w.Write("VBSP"u8);
            w.Write(20);
            for (var i = 0; i < 64; i++)
            {
                var data = lumps.GetValueOrDefault(i) ?? [];
                w.Write(1036 + (int)body.Length);
                w.Write(data.Length);
                w.Write(i == 10 ? 1 : 0);
                w.Write(0);
                body.Write(data);
            }
            w.Write(0);
            w.Write(body.ToArray());
        }));
    }

    [Fact]
    public void SealedAreasAreRoomsFoundByTheMapsOwnTree()
    {
        var rooms = Map(connected: false, flags: 4).SkyRooms()!;
        Assert.Equal(2, rooms.Count);
        // The larger area is room 0. The plane between the two leaves of that area is left out.
        Assert.Single(rooms.Nodes);
        Assert.Equal(1, rooms.RoomAt(new Vec3(10, 10, 10)));
        Assert.Equal(0, rooms.RoomAt(new Vec3(-10, 10, 10)));
        Assert.Equal(0, rooms.RoomAt(new Vec3(-500, 10, 10)));
    }

    [Fact]
    public void TheAreaAroundASkyCameraIsSceneryAndNotARoom()
    {
        var map = Map(connected: false, flags: 4, "{ \"classname\" \"sky_camera\" \"origin\" \"100 100 100\" \"scale\" \"32\" }");
        var scenery = map.Scenery()!;
        Assert.Null(map.SkyRooms());
        Assert.True(map.IsScenery(scenery, new Vec3(10, 10, 10)));
        Assert.Equal(new Vec3(320, 0, -64), scenery.Enlarge(new Vec3(110, 100, 98)));
        Assert.Null(Map(connected: false, flags: 4).Scenery());
    }

    [Fact]
    public void SceneryIsCutAwayWhereItWouldRunThroughTheMap()
    {
        var map = Map(connected: false, flags: 4, "{ \"classname\" \"sky_camera\" \"origin\" \"100 100 100\" }");
        BspFace Ground(double from, double to) => new([new(from, 0, 0), new(to, 0, 0), new(to, 50, 0), new(from, 50, 0)],
            [(0, 0), (1, 0), (1, 1), (0, 1)], new Vec3(0, 0, 1), "ground", default, null);

        var kept = Assert.Single(map.OutsideMap(map.Scenery()!, Ground(-150, 50)));
        Assert.Equal((0.0, 50.0), (kept.Vertices.Min(v => v.X), kept.Vertices.Max(v => v.X)));
        Assert.Equal(0.75, kept.Uvs.Min(t => t.U), 6);
        Assert.Empty(map.OutsideMap(map.Scenery()!, Ground(-150, -50)));
        var whole = Ground(10, 50);
        Assert.Same(whole, Assert.Single(map.OutsideMap(map.Scenery()!, whole)));
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 0)]
    public void AnAreaThatIsSeenOrHasNoSkyIsNotARoom(bool connected, int flags) =>
        Assert.Null(Map(connected, flags).SkyRooms());

    [Fact]
    public void OnlyMapsWithRoomsGetTheRoomScript()
    {
        static string Script(double[] drops, params double[][] tree) => MapUpload.Script("m",
            new UploadPlan([], []) { Textures = new Dictionary<string, UploadItem>(), Rooms = drops, RoomTree = tree }, new Dictionary<string, long>());

        Assert.DoesNotContain("SkyRooms", Script([]));
        var script = Script([0, -12.5], [1, 0, 0, 4.5, -1, -2]);
        Assert.Contains("{ 1, 0, 0, 4.5, -1, -2 },", script);
        Assert.Contains("local drops = { 0, -12.5 }", script);
        Assert.Contains("emitter.Enabled", script);
        // The water list is read from the parts when the Studio script runs.
        Assert.Contains("p.Name == \"TerrainWater\"", script);
        Assert.Contains("--WATER--", script);
        Assert.Contains("terrain.WaterColor = Color3.new(1, 1, 1)", script);
        Assert.Contains("RunContext.Client", script);
        Assert.Contains("for room = 0, 1 do", script);
    }
}
