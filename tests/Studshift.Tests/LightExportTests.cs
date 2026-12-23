using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class LightExportTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    private static (RobloxInstance? Folder, int Entities) Export(params MapEntity[] entities)
    {
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange(entities);
        return LightExport.Export(map, new CoordinateTransform(1.0 / 16));
    }

    [Fact]
    public void LampsSharingASpotBecomeOneLight()
    {
        MapEntity Lamp(string origin) => Entity(("classname", "light"), ("origin", origin), ("_light", "255 128 0 2000"), ("_quadratic_attn", "1"));
        var (folder, count) = Export(Lamp("16 16 16"), Lamp("20 16 16"), Lamp("4000 16 16"));

        Assert.Equal(3, count);
        Assert.Equal(2, folder!.Children.Count);
        var light = Assert.Single(folder.Children[0].Children);
        Assert.Equal("PointLight", light.ClassName);
        Assert.Equal(((byte)255, (byte)128, (byte)0), light.Light!.Color);
        Assert.InRange(light.Light.Range, 20, 120);
        Assert.False(folder.Children[0].CanCollide);
    }

    [Fact]
    public void SpotLightsPointTheWayTheMapAimsThem()
    {
        var (folder, _) = Export(Entity(("classname", "light_spot"), ("origin", "0 0 0"), ("_light", "255 255 255 200"),
            ("pitch", "-90"), ("angles", "0 0 0"), ("_cone", "30")));

        var holder = folder!.Children.Single();
        Assert.Equal(60, holder.Children.Single().Light!.Angle);
        Assert.Equal(1, holder.Part!.Z.Y, 6); // the front face, -Z, looks down
    }

    [Fact]
    public void LightsThatStartOffAreLeftOut()
    {
        var (folder, _) = Export(Entity(("classname", "light"), ("targetname", "a"), ("spawnflags", "1"), ("origin", "0 0 0"), ("_light", "1 1 1 1")));
        Assert.Null(folder);
    }
}
