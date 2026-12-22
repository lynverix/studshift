using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class TriggerStateTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    private static (MapModel Map, MapEntity Filtered, MapEntity Booster) Map(bool renames, string negated = "0")
    {
        var cube = Vmf.Parse(Fixtures.CubeVmf(), "cube");
        var filtered = Entity(("classname", "trigger_teleport"), ("target", "d"), ("filtername", "only_players"));
        var booster = Entity(("classname", "trigger_multiple"), ("OnEndTouch", "!activator\u001bAddOutput\u001bbasevelocity 0 0 320\u001b0\u001b-1"));
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange([filtered, booster, Entity(("classname", "info_teleport_destination"), ("targetname", "d")),
            Entity(("classname", "filter_activator_class"), ("targetname", "only_players"), ("filterclass", "player"), ("Negated", negated))]);
        if (renames) map.Entities.Add(Entity(("classname", "trigger_multiple"), ("OnStartTouch", "!activator,AddOutput,classname safe,0,-1")));
        map.Brushes.Add(new MapBrush(1, cube.Brushes[0].Sides, 0, filtered));
        map.Brushes.Add(new MapBrush(2, cube.Brushes[0].Sides, 0, booster));
        return (map, filtered, booster);
    }

    [Theory]
    [InlineData(true, "0", true)]
    [InlineData(false, "0", false)]
    [InlineData(false, "1", true)]
    public void TeleportsThatDoNotAlwaysFireAreLeftUnnamed(bool renames, string negated, bool conditional)
    {
        var (map, filtered, _) = Map(renames, negated);
        var naming = StrafesNetNaming.Plan(map);

        Assert.Equal(conditional, naming.IsConditional(filtered));
        Assert.Equal(conditional, naming.TriggerName(filtered) is null);
    }

    [Fact]
    public void BaseVelocityTriggersBecomeBoosters()
    {
        var (map, _, booster) = Map(renames: true);
        Assert.Equal(new Vec3(0, 0, 320), StrafesNetNaming.Boost(booster));

        var (root, _) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(map));
        var parts = root.Children.Single(c => c.Name == "Triggers").Children;
        var pad = Assert.Single(parts, p => p.Velocity != null);
        Assert.Equal(("Booster", new Vec3(0, 20, 0)), (pad.Name, pad.Velocity));
        Assert.Single(parts, p => p.Attributes.Any(a => a.Key == "Studshift_Conditional"));

        var xml = new MemoryStream();
        RobloxModelWriter.Write(xml, root);
        Assert.Contains("name=\"Velocity\"", System.Text.Encoding.UTF8.GetString(xml.ToArray()));
    }
}
