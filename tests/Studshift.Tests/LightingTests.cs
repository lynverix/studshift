using System.Xml.Linq;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class LightingTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    private static RobloxLighting Read(params MapEntity[] entities)
    {
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange(entities);
        return LightingExport.Read(map, new CoordinateTransform(1.0 / 16));
    }

    // Lighting:GetSunDirection as measured in Studio.
    private static (double X, double Y, double Z) Sun(RobloxLighting l)
    {
        var theta = (l.ClockTime - 6) * 15 * Math.PI / 180;
        var phi = (l.GeographicLatitude - 23.5) * Math.PI / 180;
        return (Math.Cos(theta) * Math.Cos(phi), Math.Sin(theta) * Math.Cos(phi), Math.Sin(phi));
    }

    [Theory]
    [InlineData("-70", "0 90 0", 0, 0.9397, 0.3420)]
    [InlineData("-45", "0 0 0", -0.7071, 0.7071, 0)]
    [InlineData("-30", "0 270 0", 0, 0.5, -0.8660)]
    [InlineData("-90", "0 0 0", 0, 1, 0)]
    public void SunPointsWhereSourceLightsFrom(string pitch, string angles, double x, double y, double z)
    {
        var sun = Sun(Read(Entity(("classname", "light_environment"), ("pitch", pitch), ("angles", angles))));
        Assert.Equal(x, sun.X, 3);
        Assert.Equal(y, sun.Y, 3);
        Assert.Equal(z, sun.Z, 3);
    }

    [Fact]
    public void ColorsBrightnessAndFogComeFromTheMap()
    {
        var l = Read(
            Entity(("classname", "light_environment"), ("_light", "240 255 255 140"), ("_ambient", "251 252 255 30")),
            Entity(("classname", "env_fog_controller"), ("fogenable", "1"), ("fogcolor", "10 20 30"), ("fogstart", "-160"), ("fogend", "3200")));
        Assert.Equal((240, 255, 255), l.SunColor);
        Assert.Equal(1.4, l.Brightness, 3);
        Assert.Equal((95, 95, 96), l.Ambient);
        Assert.Equal((10, 20, 30), l.FogColor);
        Assert.Equal(0, l.FogStart);
        Assert.Equal(200, l.FogEnd);
    }

    [Fact]
    public void MapWithoutLightingEntitiesGetsReadableDefaults()
    {
        var l = Read(Entity(("classname", "env_fog_controller"), ("fogenable", "0"), ("fogend", "100")));
        Assert.Equal((70, 70, 70), l.Ambient);
        Assert.Equal(2, l.Brightness);
        Assert.Equal(100000, l.FogEnd);
        Assert.True(Sun(l).Y > 0.5);
    }

    [Fact]
    public void UserChangesGoOverTheFlatLightOfABakedMap()
    {
        var map = Read(Entity(("classname", "env_fog_controller"), ("fogenable", "1"), ("fogend", "1600"), ("fogcolor", "10 20 30")));

        var baked = LightingExport.Edited(map, null, baked: true);
        Assert.Equal(((255, 255, 255), 0d, 100000d), (baked.Ambient, baked.Brightness, baked.FogEnd));
        // Off until asked for, and then with the map's own distances.
        Assert.Equal(100, LightingExport.Edited(map, new LightingEdit(Fog: true), baked: true).FogEnd);
        Assert.Contains(LightingExport.BakedMark, LightingExport.Script(baked).Source);
        Assert.DoesNotContain(LightingExport.BakedMark, LightingExport.Script(map).Source);

        var edited = LightingExport.Script(LightingExport.Edited(map, new LightingEdit(Ambient: "#102030", Exposure: 0.5, Fog: false), baked: true)).Source!;
        Assert.Contains("l.Ambient = Color3.fromRGB(16, 32, 48)", edited);
        Assert.Contains("l.OutdoorAmbient = Color3.fromRGB(255, 255, 255)", edited);
        Assert.Contains("l.ExposureCompensation = 0.5", edited);
        Assert.Contains("l.FogStart = 100000", edited);
        Assert.Contains("l.FogEnd = 100000", edited);
        Assert.Equal((10, 20, 30), LightingExport.Edited(map, new LightingEdit(FogColor: "junk"), baked: false).FogColor);
    }

    [Fact]
    public void FogThatNeverTurnsSolidEndsFurtherAway() => Assert.Equal(10000,
        Read(Entity(("classname", "env_fog_controller"), ("fogenable", "1"), ("fogend", "32000"), ("fogmaxdensity", ".2"))).FogEnd, 6);

    [Fact]
    public void ScriptSetsLightingAndParentsItsChildren()
    {
        var script = LightingExport.Script(Read(Entity(("classname", "light_environment"), ("_light", "junk\"] os.exit() --"))));
        var xml = new MemoryStream();
        RobloxModelWriter.Write(xml, script);
        xml.Position = 0;
        var item = XDocument.Load(xml).Descendants("Item").First();
        string Property(string name) => item.Element("Properties")!.Elements().Single(e => e.Attribute("name")!.Value == name).Value;

        Assert.Equal("Script", item.Attribute("class")!.Value);
        Assert.Equal("LightingScript", Property("Name"));
        Assert.Equal("0", Property("RunContext"));
        var source = Property("Source");
        Assert.Contains("local l = game:GetService(\"Lighting\")", source);
        Assert.Contains("l.OutdoorAmbient = Color3.fromRGB(70, 70, 70)", source);
        Assert.Contains("l.GeographicLatitude = ", source);
        Assert.Contains("child.Parent = l", source);
        Assert.Equal("ColorCorrectionEffect", script.Children.Single().ClassName);
        Assert.DoesNotContain("os.exit", source);
    }
}
