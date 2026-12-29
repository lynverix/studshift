using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class ParticleExportTests
{
    private static MapEntity Entity(params (string Key, string Value)[] pairs) =>
        new([.. pairs.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    private static MapModel Map()
    {
        var dust = Entity(("classname", "func_dustmotes"), ("SpawnRate", "45"), ("Color", "10 20 30"));
        var map = new MapModel { Name = "m" };
        map.Entities.Add(dust);
        map.Entities.Add(Entity(("classname", "env_smokestack"), ("origin", "16 32 48"), ("Speed", "20"), ("JetLength", "120")));
        map.Entities.Add(Entity(("classname", "env_fire"), ("origin", "0 0 0"), ("StartDisabled", "1")));
        // A box 160 x 320 x 80 units.
        static MapSide Side(double x, double y, double z, double d) => new(new Plane(new Vec3(x, y, z), d), "tools/toolstrigger");
        map.Brushes.Add(new MapBrush(1, [Side(1, 0, 0, 160), Side(-1, 0, 0, 0), Side(0, 1, 0, 320), Side(0, -1, 0, 0), Side(0, 0, 1, 80), Side(0, 0, -1, 0)], 0, dust));
        return map;
    }

    private static RobloxInstance Model()
    {
        var root = new RobloxInstance("Model", "m");
        root.Children.Add(ParticleExport.Export(Map(), new CoordinateTransform(1.0 / 16)).Folder!);
        return root;
    }

    [Fact]
    public void VolumesAndPointsBecomeEmittersAndSwitchedOffOnesDoNot()
    {
        var (folder, entities) = ParticleExport.Export(Map(), new CoordinateTransform(1.0 / 16));

        Assert.Equal(2, entities);
        var dust = folder!.Children[0];
        Assert.Equal(new Vec3(10, 5, 20), dust.Part!.Size);
        Assert.Equal(new Vec3(5, 2.5, -10), dust.Part.Position);
        var emitter = dust.Children[0].Particles!;
        Assert.Equal(("mote", 45.0, ((byte)10, (byte)20, (byte)30)), (emitter.Style, emitter.Rate, emitter.Color));
        var smoke = folder.Children[1].Children[0].Particles!;
        Assert.Equal((6.0, 1.25), (smoke.LifeMax, smoke.SpeedMax));
    }

    [Fact]
    public void ASpriteBecomesAGlowTheAmountSliderLeavesAlone()
    {
        var map = new MapModel { Name = "m" };
        map.Entities.Add(Entity(("classname", "env_sprite"), ("origin", "0 0 0"), ("rendercolor", "1 2 3"), ("scale", "2")));
        var root = new RobloxInstance("Model", "m");
        root.Children.Add(ParticleExport.Export(map, new CoordinateTransform(1.0 / 16)).Folder!);

        MapEdits.Apply(root, 1.0 / 16, new Edits(ParticleAmount: 0));

        var halo = root.Children[0].Children[0].Children[0].Particles!;
        Assert.Equal(("halo", 4.0, 8.0, ((byte)1, (byte)2, (byte)3)), (halo.Style, halo.Rate, halo.StartSize, halo.Color));
    }

    [Fact]
    public void WaterKeepsItsHueAndIsBright()
    {
        var teal = VisualExport.WaterColor([70 / 255.0, 150 / 255.0, 150 / 255.0]);

        Assert.Equal(0.85, teal[1], 6);
        Assert.Equal(teal[1], teal[2], 6);
        Assert.True(teal[0] < 0.3);
    }

    [Fact]
    public void MurkyWaterKeepsItsOwnDarkColourAndNoWaterTurnsWhite()
    {
        var murky = VisualExport.WaterColor([50 / 255.0, 40 / 255.0, 25 / 255.0]);
        Assert.Equal([118, 94, 59], murky.Select(c => (int)Math.Round(c * 255)));
        Assert.Equal(murky, VisualExport.TerrainWaterColor([50 / 255.0, 40 / 255.0, 25 / 255.0]));

        Assert.Null(VisualExport.TerrainWaterColor([0.1, 0.4, 0.8]));
        Assert.Null(VisualExport.TerrainWaterColor([0.9, 0.9, 0.95]));
        Assert.True(VisualExport.WaterColor([0.9, 0.9, 0.95]).Min() < 0.6);

        Assert.Contains("Color3.fromRGB(118, 94, 59)", TerrainWater.Script(murky).Source);
        Assert.Contains("Color3.fromRGB(66, 94, 118)", TerrainWater.Script().Source);
    }

    [Fact]
    public void AmountAndColourCanBeEdited()
    {
        var root = Model();
        var key = MapEdits.Apply(root, 1.0 / 16, new Edits())[0].Key;

        MapEdits.Apply(root, 1.0 / 16, new Edits(new() { [key] = new PartEdit(Rate: 10, Color: "#ff0000") }, ParticleAmount: 2));

        var emitter = root.Children[0].Children[0].Children[0].Particles!;
        Assert.Equal((20.0, ((byte)255, (byte)0, (byte)0)), (emitter.Rate, emitter.Color));
    }

    [Fact]
    public void BothWritersWriteTheEmitter()
    {
        var root = Model();
        using MemoryStream binary = new(), xml = new();
        RobloxBinaryWriter.Write(binary, root);
        RobloxModelWriter.Write(xml, root);

        var text = System.Text.Encoding.UTF8.GetString(xml.ToArray());
        Assert.Contains("<ColorSequence name=\"Color\">", text);
        Assert.Contains("<NumberRange name=\"Lifetime\">", text);
        Assert.Contains("rbxasset://textures/particles/smoke_main.dds", text);
        Assert.True(binary.ToArray().AsSpan().IndexOf("SpreadAngle"u8) > 0);
    }
}
