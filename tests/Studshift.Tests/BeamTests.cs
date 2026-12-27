using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class BeamTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    [Fact]
    public void BeamsThatStartOnBecomeGlowingPartsBetweenTheirEnds()
    {
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange([
            Entity(("classname", "env_beam"), ("origin", "0 0 0"), ("targetpoint", "160 0 0"), ("spawnflags", "1"), ("rendercolor", "255 0 0"), ("BoltWidth", "4")),
            Entity(("classname", "env_beam"), ("origin", "0 0 0"), ("targetpoint", "160 0 0"), ("spawnflags", "0")),
            Entity(("classname", "env_laser"), ("origin", "0 0 0"), ("LaserTarget", "end"), ("spawnflags", "1")),
            Entity(("classname", "env_laser"), ("origin", "0 0 0"), ("LaserTarget", "gone"), ("spawnflags", "1")),
            Entity(("classname", "info_target"), ("targetname", "end"), ("origin", "0 0 320"))]);

        var beams = BeamExport.Export(map, new CoordinateTransform(1.0 / 16))!.Children;

        Assert.Equal(2, beams.Count);
        Assert.Equal(new Vec3(0.25, 0.25, 10), beams[0].Part!.Size);
        Assert.Equal(new Vec3(5, 0, 0), beams[0].Part!.Position);
        Assert.Equal(20, beams[1].Part!.Corners().Max(c => c.Y), 1);
        Assert.All(beams, b => Assert.True(b is { Neon: true, CanCollide: false }));

        var root = new RobloxInstance("Model", "m");
        root.Children.AddRange(beams);
        Assert.Equal([255, 0, 0], MapEdits.Apply(root, 1.0 / 16, new Edits())[0].Beam!);
        var file = new MemoryStream();
        RobloxBinaryWriter.Write(file, root);
        Assert.Contains("Material", System.Text.Encoding.Latin1.GetString(file.ToArray()));
    }
}
