using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class SpawnNamingTests
{
    private readonly MapModel _map = new() { Name = "m" };

    private MapEntity Point(string classname, string? name, double x)
    {
        var entity = new MapEntity([new("classname", classname), new("targetname", name ?? ""), new("origin", FormattableString.Invariant($"{x} 0 0"))]);
        _map.Entities.Add(entity);
        return entity;
    }

    private MapEntity Trigger(double x, double half, params (string Key, string Value)[] properties)
    {
        var entity = new MapEntity([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);
        _map.Entities.Add(entity);
        Brush(entity, new Vec3(x, 0, 0), half);
        return entity;
    }

    private void Brush(MapEntity? entity, Vec3 at, double half) => _map.Brushes.Add(new MapBrush(_map.Brushes.Count + 1,
        [.. new[] { new Vec3(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) }
            .Select(n => new MapSide(new Plane(n, n.Dot(at) + half), ""))], 0, entity));

    private MapEntity Zone(string name, double x) => Trigger(x, 100, ("classname", "trigger_multiple"), ("targetname", name));
    private MapEntity Teleport(string target, double x) => Trigger(x, 50, ("classname", "trigger_teleport"), ("target", target));

    // A hub with a pad to each course, laid out like surf_me.
    private void Hub()
    {
        Point("info_player_terrorist", null, 0);
        string[] courses = ["hubtele", "tele1", "tele2", "maltbonus", "xtrabonus"];
        string[] zones = ["", "stage1_start", "stage2_start", "bonus2_start", "bonus1_start"];
        for (var i = 0; i < courses.Length; i++)
        {
            Point("info_teleport_destination", courses[i], i * 10000);
            if (i > 0) Zone(zones[i], i * 10000);
            Teleport(courses[i], i * 10000 + 3000);
        }
        Zone("stage2_end", 25000);
        Zone("bonus1_end", 45000);
        Zone("bonus2_end", 35000);
    }

    [Fact]
    public void BonusesKeepTheNumbersInTheirNames()
    {
        Hub();
        var naming = StrafesNetNaming.Plan(_map);

        Assert.Equal(["Bonus1Finish", "Bonus1Start", "Bonus2Finish", "Bonus2Start", "MapFinish", "MapStart"],
            _map.Entities.Select(naming.Zone).OfType<string>().Order(StringComparer.Ordinal));
        Assert.Equal("Bonus1Start", naming.Zone(_map.Entities.Single(e => e.Get("targetname") == "bonus1_start")));
    }

    [Fact]
    public void TriggersAreSortedIntoAFolderForEachCourse()
    {
        Hub();
        var (root, _) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));
        var folders = root.Children.Single(c => c.Name == "Triggers").Children.Where(c => c.ClassName == "Folder").ToList();

        Assert.Equal(["Bonus1", "Bonus2", "Lobby", "Map", "Stage1", "Stage2"], folders.Select(f => f.Name).Order(StringComparer.Ordinal));
        Assert.Contains("MapStart", folders.Single(f => f.Name == "Map").Children.Select(c => c.Name));
        Assert.Contains("Bonus1Finish", folders.Single(f => f.Name == "Bonus1").Children.Select(c => c.Name));
    }

    // surf_shodan marks each bonus start with a trigger named like its destination, and has no end zones.
    [Fact]
    public void ATriggerNamedLikeTheBonusDestinationItSurroundsIsItsStart()
    {
        Point("info_teleport_destination", "b2", 0);
        Zone("b2", 0);
        Zone("b3", 9000);
        Teleport("b2", 500);

        var naming = StrafesNetNaming.Plan(_map);

        Assert.Equal(["Bonus2Start"], _map.Entities.Select(naming.Zone).OfType<string>());
    }

    [Fact]
    public void TheLobbyIsSpawnZeroAndEachStageHasItsOwnNumber()
    {
        Hub();
        var naming = StrafesNetNaming.Plan(_map);

        Assert.Equal([(0, "hubtele", "lobby"), (1, "tele1", "stage 1"), (2, "tele2", "stage 2"), (3, "xtrabonus", "bonus 1"), (4, "maltbonus", "bonus 2")],
            naming.Spawns.Select(s => (s.Number, s.Source, s.Place!)));
        Assert.DoesNotContain(naming.Spawns, s => s.Guessed);
    }

    [Fact]
    public void WithoutALobbyThePlayersBeginAtSpawnOne()
    {
        Point("info_player_terrorist", null, 0);
        Point("info_teleport_destination", "tele", 0);
        Zone("map_start", 0);
        Teleport("tele", 3000);

        Assert.Equal((1, "stage 1"), StrafesNetNaming.Plan(_map).Spawns.Select(s => (s.Number, s.Place)).Single());
    }

    [Fact]
    public void TeleportsBackToALowerSpawnAreForced()
    {
        Hub();
        var back = Teleport("tele1", 20200);
        var naming = StrafesNetNaming.Plan(_map);

        Assert.Equal("ForceTrigger1", naming.TriggerName(back));
        Assert.Equal("ForceTrigger0", naming.TriggerName(_map.Entities.Single(e => e.Get("target") == "hubtele")));
        Assert.Equal("Trigger2", naming.TriggerName(_map.Entities.Single(e => e.Get("target") == "tele2")));
    }

    [Fact]
    public void ATeleportToNowhereIsLeftUnnamedAndReported()
    {
        Hub();
        var broken = Teleport("InstanceAuto11-tele4", 22000);
        var naming = StrafesNetNaming.Plan(_map);

        Assert.Null(naming.TriggerName(broken));
        Assert.Contains(naming.Warnings, w => w.Contains("InstanceAuto11-tele4"));
    }

    [Theory]
    [InlineData("bonus1_end", true)]
    [InlineData("other", false)]
    public void TheTeleportBehindAFinishWorksWhenTheFinishUnlocksIt(string setter, bool works)
    {
        Hub();
        Trigger(45000, 100, ("classname", "trigger_multiple"), ("targetname", setter), ("OnStartTouch", "!activator,AddOutput,targetname done,0,-1"));
        _map.Entities.Add(new MapEntity([new("classname", "filter_activator_name"), new("targetname", "f"), new("filtername", "done")]));
        var exit = Trigger(45200, 50, ("classname", "trigger_teleport"), ("target", "hubtele"), ("filtername", "f"));

        Assert.Equal(works, StrafesNetNaming.Plan(_map).TriggerName(exit) != null);
    }

    [Theory]
    [InlineData(200, 1)]
    [InlineData(5000, 2)]
    public void AStartOfSeveralBrushesIsOnePartUnlessItWouldBeMostlyEmpty(double apart, int parts)
    {
        var zone = Zone("map_start", 0);
        Brush(zone, new Vec3(apart, 0, 0), 100);

        var (root, report) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));
        var made = root.Triggers();

        Assert.Equal(Enumerable.Repeat("MapStart", parts), made.Select(p => p.Name));
        Assert.Contains(report.Warnings, w => w.StartsWith("MapStart") && w.Contains("2 "));
        if (parts == 1) Assert.Equal(25, made[0].Part!.Size.X, 6);
    }

    [Fact]
    public void RestartingAtAStartLandsWhereItsSpawnDoes()
    {
        Hub();
        // The stage 1 zone is x 9900 to 10100 and its spawn, facing along x, is moved towards the front.
        var at = ((List<MapEntity>)_map.Entities).FindIndex(e => e.Get("targetname") == "tele1");
        _map.Entities[at] = new MapEntity([new("classname", "info_teleport_destination"), new("targetname", "tele1"), new("origin", "10060 0 0")]);

        var root = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map)).Root;
        var start = root.Triggers().Single(c => c.Name == "MapStart").Part!;

        Assert.Equal(10060 / 16.0, start.Position.X, 6);
        // A thin slab standing where the floor would be, at the spawn's destination.
        Assert.Equal(4, start.Position.Y, 6);
        Assert.Equal(8, start.Corners().Max(c => c.Y) - start.Corners().Min(c => c.Y), 6);
        // The front edge stays at 10100; the back one moves in.
        Assert.Equal(10100 / 16.0, start.Corners().Max(c => c.X), 6);
        Assert.Equal(10020 / 16.0, start.Corners().Min(c => c.X), 6);

        // Over a floor below the spawn, the slab goes down onto it, under whatever hangs round the spawn.
        Brush(null, new Vec3(10060, 0, -300), 100);
        _map.Brushes[^1] = _map.Brushes[^1] with { Contents = 1 };
        var lower = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map)).Root
            .Triggers().Single(c => c.Name == "MapStart").Part!;
        Assert.Equal(-200 / 16.0 + 4, lower.Position.Y, 6);
    }

    [Fact]
    public void AStartThatRingsATowerIsOnePart()
    {
        var zone = Zone("map_start", 0);
        foreach (var (x, y) in new[] { (200, 0), (400, 0), (600, 0), (800, 0), (0, 200), (0, 400), (0, 600), (0, 800), (800, 200), (800, 400), (800, 600), (800, 800), (200, 800), (400, 800), (600, 800) })
            Brush(zone, new Vec3(x, y, 0), 100);

        var (root, _) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));

        Assert.Equal(62.5, Assert.Single(root.Triggers()).Part!.Size.X, 6);
    }

    // A box round a finish that frames a pit would end the run in mid air above it. StrafesNET allows several finish parts.
    [Theory]
    [InlineData(200)]
    [InlineData(5000)]
    public void AFinishKeepsTheShapeOfItsBrushes(double apart)
    {
        var zone = Zone("map_end", 0);
        Brush(zone, new Vec3(apart, 0, 0), 100);

        var (root, _) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));
        var made = root.Triggers();

        Assert.Equal(["MapFinish", "MapFinish"], made.Select(p => p.Name));
        Assert.All(made, p => Assert.Equal(12.5, p.Part!.Size.X, 6));
    }

    [Fact]
    public void ASlantedFinishIsNotBoxed()
    {
        var zone = Zone("map_end", 0);
        _map.Brushes.Clear();
        var slant = new Vec3(1, 0, 1).Normalized();
        _map.Brushes.Add(new MapBrush(1,
            [.. new[] { new Vec3(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, -1), slant }
                .Select(n => new MapSide(new Plane(n, n == slant ? 0 : 100), ""))], 0, zone));

        var (_, report) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));

        Assert.True(report.MaxProtrusionStuds < 0.02);
    }

    // CS:GO maps such as surf_ameliorate name stages "mapZoneStage2" and share the main course with a bonus.
    [Fact]
    public void StageZonesWithoutTheWordStartAndSharedCoursesWork()
    {
        Point("info_player_terrorist", null, 0);
        Point("info_teleport_destination", "mapSpawn", 0);
        for (var stage = 1; stage <= 2; stage++)
        {
            Point("info_teleport_destination", "mapStage" + stage, stage * 10000);
            Zone("mapZoneStage" + stage, stage * 10000);
        }
        Zone("mapZoneEnd", 25000);
        Trigger(0, 200, ("classname", "trigger_multiple"), ("OnStartTouch", "!activator,AddOutput,targetname playingMap,0,-1"));
        foreach (var (filter, name) in new[] { ("main", "playingMap"), ("bonus", "playingBonus") })
            _map.Entities.Add(new MapEntity([new("classname", "filter_activator_name"), new("targetname", filter), new("filtername", name)]));
        Trigger(30000, 200, ("classname", "trigger_multiple"), ("OnStartTouch", "!activator,AddOutput,targetname playingBonus,0,-1"));
        Teleport("mapSpawn", 5000);
        Teleport("mapStage1", 13000);
        var main = Trigger(23000, 50, ("classname", "trigger_teleport"), ("target", "mapStage2"), ("filtername", "main"));
        var bonus = Trigger(23000, 50, ("classname", "trigger_teleport"), ("target", "mapSpawn"), ("filtername", "bonus"));

        var naming = StrafesNetNaming.Plan(_map);

        Assert.Equal([(0, "mapSpawn"), (1, "mapStage1"), (2, "mapStage2")], naming.Spawns.Select(s => (s.Number, s.Source)));
        Assert.Equal("Trigger2", naming.TriggerName(main));
        Assert.Null(naming.TriggerName(bonus));
        Assert.Equal(["MapFinish", "MapStart"], _map.Entities.Select(naming.Zone).OfType<string>().Order());
    }

    [Fact]
    public void ThePreviewLearnsWhereSpawnsAndTeleportsBelong()
    {
        Hub();
        var (root, _) = CollisionExporter.Export(_map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(_map));
        var found = MapEdits.Apply(root, 1.0 / 16, new Edits());

        Assert.Equal(("stage 2", "tele2"), found.Where(p => p.Name == "Spawn2").Select(p => (p.Place, p.Source)).Single());
        Assert.Equal("tele2", found.Single(p => p.Name == "Trigger2").Source);
    }
}
