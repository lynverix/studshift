using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class PropTests
{
    /// <summary>A one-ledge PHY holding a box of the given half extents in Source units.</summary>
    private static byte[] BoxPhy(double hx, double hy, double hz)
    {
        const double metres = 0.0254;
        // Corner index bits: x, y, z.
        int[][] triangles =
        [
            [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3], [0, 4, 5], [0, 5, 1],
            [2, 3, 7], [2, 7, 6], [0, 1, 3], [0, 3, 2], [4, 6, 7], [4, 7, 5],
        ];
        var stream = new MemoryStream();
        var w = new BinaryWriter(stream);
        const int ledge = 48 + 28, pointsAt = 16 + 12 * 16;
        w.Write(16); w.Write(0); w.Write(1); w.Write(0);
        w.Write(28 + ledge + pointsAt + 8 * 16);
        w.Write("VPHY"u8); w.Write(new byte[24]);
        w.Write(new byte[32]); w.Write(48); w.Write(new byte[12]); // compact surface
        w.Write(0); w.Write(28); w.Write(new byte[20]);            // leaf node
        w.Write(pointsAt); w.Write(0); w.Write(0); w.Write((short)12); w.Write((short)0);
        foreach (var t in triangles)
        {
            w.Write(0);
            foreach (var corner in t) w.Write(corner);
        }
        for (var i = 0; i < 8; i++)
        {
            double x = (i & 1) != 0 ? hx : -hx, y = (i & 2) != 0 ? hy : -hy, z = (i & 4) != 0 ? hz : -hz;
            w.Write((float)(x * metres)); w.Write((float)(-z * metres)); w.Write((float)(y * metres)); w.Write(0f);
        }
        return stream.ToArray();
    }

    [Fact]
    public void SolidPropsBecomePlacedCollisionParts()
    {
        using var temp = new TempDir();
        temp.Write("models/ramp.phy", BoxPhy(64, 16, 8));
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, [temp.Root]);
        var map = new MapModel { Name = "m" };
        MapEntity Prop(string solid) => new([.. new[]
        {
            ("classname", "prop_static"), ("model", "models/ramp.mdl"), ("solid", solid),
            ("origin", "160 0 32"), ("angles", "0 90 0"),
        }.Select(p => KeyValuePair.Create(p.Item1, p.Item2))]);
        map.Entities.Add(Prop("6"));
        map.Entities.Add(Prop("0"));

        Assert.Equal(1, PropCollision.Add(map, assets));
        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16));
        var part = Assert.Single(root.Children.Single(f => f.Name == "Props").Children).Part!;
        Assert.Equal(1, report.Exported);
        // Yaw 90 turns the long axis from Source X to Source Y, which is Roblox -Z.
        var extent = new[] { 0, 1, 2 }.Select(axis => part.Corners().Select(c => new[] { c.X, c.Y, c.Z }[axis]))
            .Select(v => Math.Round(v.Max() - v.Min(), 3)).ToArray();
        Assert.Equal([2, 1, 8], extent);
        Assert.Equal((10, 2, 0), (Math.Round(part.Position.X, 3), Math.Round(part.Position.Y, 3), Math.Round(part.Position.Z, 3)));
        Assert.Throws<InvalidDataException>(() => Phy.Parse(new byte[8]));
    }

    [Fact]
    public void MomentumTimerZonesAndBonusSpawnsAreNamed()
    {
        var map = new MapModel { Name = "m" };
        MapEntity Entity(params (string, string)[] p) => new([.. p.Select(x => KeyValuePair.Create(x.Item1, x.Item2))]);
        var cube = Vmf.Parse(Fixtures.CubeVmf("tools/toolstrigger"), "c").Brushes[0];
        foreach (var (kind, track) in new[] { ("start", "0"), ("stop", "0"), ("start", "2"), ("stop", "2") })
        {
            var zone = Entity(("classname", $"trigger_momentum_timer_{kind}"), ("track_number", track));
            map.Entities.Add(zone);
            map.Brushes.Add(cube with { Id = map.Brushes.Count + 1, Entity = zone });
        }
        var teleport = Entity(("classname", "trigger_teleport"), ("target", "b2_tele"));
        map.Entities.Add(teleport);
        map.Entities.Add(Entity(("classname", "info_teleport_destination"), ("targetname", "b2_tele"), ("origin", "0 0 0")));
        map.Brushes.Add(cube with { Id = 9, Entity = teleport });

        var naming = StrafesNetNaming.Plan(map);
        Assert.Equal(2, naming.Mapping["b2_tele"]);
        var (root, _) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: naming);
        var folders = root.Children.Single(f => f.Name == "Triggers").Children;
        Assert.Equal(["Map", "Bonus2"], folders.Select(f => f.Name));
        var triggers = folders.SelectMany(f => f.Children).ToList();
        Assert.Equal(["MapStart", "MapFinish", "Bonus2Start", "Bonus2Finish", "Trigger2"], triggers.Select(t => t.Name));
        Assert.All(triggers, t => Assert.False(t.CanCollide));
    }
}
