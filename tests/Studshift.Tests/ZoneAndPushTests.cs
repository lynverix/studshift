using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class ZoneAndPushTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    [Theory]
    [InlineData("start_trigger", "MapStart")]
    [InlineData("end_trigger", "MapFinish")]
    [InlineData("map_end", "MapFinish")]
    [InlineData("main_start", "MapStart")]
    [InlineData("main_end", "MapFinish")]
    [InlineData("zone_start", "MapStart")]
    [InlineData("startbonus_trigger", "Bonus1Start")]
    [InlineData("endbonus_trigger", "Bonus1Finish")]
    [InlineData("b2_start", "Bonus2Start")]
    [InlineData("bonus3_end", "Bonus3Finish")]
    [InlineData("cp1_trigger", null)]
    [InlineData("stage2_start", null)]
    [InlineData("restart", null)]
    public void TimerZonesAreReadFromTriggerNames(string targetname, string? expected)
    {
        Assert.Equal(expected, StrafesNetNaming.ZoneName(Entity(("classname", "trigger_multiple"), ("targetname", targetname))));
        Assert.Null(StrafesNetNaming.ZoneName(Entity(("classname", "trigger_teleport"), ("targetname", targetname))));
    }

    [Fact]
    public void BonusZonesOnTopOfTheMapZonesAreLeftOut()
    {
        var cube = Vmf.Parse(Fixtures.CubeVmf(), "cube").Brushes[0].Sides;
        var map = new MapModel { Name = "m" };
        foreach (var (name, id) in new[] { ("startbonus_trigger", 1), ("start_trigger", 2) })
        {
            var entity = Entity(("classname", "trigger_multiple"), ("targetname", name));
            map.Entities.Add(entity);
            map.Brushes.Add(new MapBrush(id, cube, 0, entity));
        }

        var naming = StrafesNetNaming.Plan(map);

        Assert.Null(naming.Zone(map.Entities[0]));
        Assert.Equal("MapStart", naming.Zone(map.Entities[1]));
        Assert.Contains(naming.Warnings, w => w.StartsWith("Bonus1Start"));
    }

    [Theory]
    [InlineData(300, "Bonus1Start", "Bonus1Finish")]
    [InlineData(9000, null, null)]
    public void ACourseNothingLeadsToIsTakenForABonus(double end, string? start, string? finish)
    {
        var map = new MapModel { Name = "m" };
        map.Entities.Add(Entity(("classname", "info_teleport_destination"), ("targetname", "course"), ("origin", "0 0 0")));
        MapEntity Box(int id, Vec3 at, double half, params (string, string)[] properties)
        {
            var entity = Entity(properties);
            map.Entities.Add(entity);
            map.Brushes.Add(new MapBrush(id, [.. new[] { new Vec3(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) }
                .Select(n => Side(n, n.Dot(at) + half))], 0, entity));
            return entity;
        }
        var first = Box(1, default, 50, ("classname", "trigger_multiple"));
        Box(2, new Vec3(0, 0, -2000), 1000, ("classname", "trigger_teleport"), ("target", "course"));
        var last = Box(3, new Vec3(end, 0, 0), 50, ("classname", "trigger_teleport"), ("target", "course"));

        var naming = StrafesNetNaming.Plan(map);

        Assert.Equal(start, naming.Zone(first));
        Assert.Equal(finish, naming.Zone(last));
        Assert.Equal(finish is null, naming.TriggerName(last) != null);
    }

    private static MapSide Side(Vec3 normal, double distance) =>
        Vmf.Parse(Fixtures.CubeVmf(), "cube").Brushes[0].Sides[0] with { Plane = new Plane(normal, distance) };

    [Fact]
    public void TimerTriggersWinOverTriggerNames()
    {
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange([
            Entity(("classname", "trigger_momentum_timer_start"), ("track_number", "0")),
            Entity(("classname", "trigger_multiple"), ("targetname", "map_start"))]);

        var naming = StrafesNetNaming.Plan(map);

        Assert.Equal("MapStart", naming.Zone(map.Entities[0]));
        Assert.Null(naming.Zone(map.Entities[1]));
    }

    [Theory]
    [InlineData("0 90 0", 0, 400, 0)]
    [InlineData("-90 0 0", 0, 0, 400)]
    public void PushTriggersBoostAlongTheirDirection(string direction, double x, double y, double z)
    {
        var push = StrafesNetNaming.Boost(Entity(("classname", "trigger_push"), ("speed", "400"), ("pushdir", direction)));

        Assert.Equal(new Vec3(x, y, z), push);
        Assert.Null(StrafesNetNaming.Boost(Entity(("classname", "trigger_push"), ("speed", "400"), ("StartDisabled", "1"))));
    }
}
