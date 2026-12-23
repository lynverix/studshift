using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class MovingBrushTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    private static RobloxInstance Export(MapModel map, MapEntity owner, string material = "a/b")
    {
        var cube = Vmf.Parse(Fixtures.CubeVmf(), "c").Brushes[0];
        map.Entities.Add(owner);
        map.Brushes.Add(new MapBrush(1, [.. cube.Sides.Select(s => new MapSide(s.Plane, material))], 1, owner));
        var (root, _) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(map));
        return root.Children.SelectMany(f => f.Children).Single(p => p.ClassName == "Part" && p.Name != "StudshiftOrigin");
    }

    [Theory]
    [InlineData("65", false)]
    [InlineData("1", true)]
    public void RotatingBrushesMarkedNotSolidCanBePassed(string flags, bool solid) =>
        Assert.Equal(solid, Export(new MapModel { Name = "m" }, Entity(("classname", "func_rotating"), ("spawnflags", flags))).CanCollide);

    [Theory]
    [InlineData("door_left", false)]
    [InlineData("other", true)]
    public void DoorsTheMapOpensCanBePassed(string opened, bool solid)
    {
        var map = new MapModel { Name = "m" };
        map.Entities.Add(Entity(("classname", "trigger_multiple"), ("OnStartTouch", $"{opened}\u001bOpen\u001b\u001b0\u001b-1")));

        Assert.Equal(solid, Export(map, Entity(("classname", "func_door"), ("targetname", "door_left"))).CanCollide);
    }

    [Fact]
    public void ScriptedLaunchesBecomeSetVelocityParts()
    {
        var part = Export(new MapModel { Name = "m" }, Entity(("classname", "trigger_multiple"),
            ("OnStartTouch", "!activator\u001bRunScriptCode\u001bself.SetAbsVelocity(Vector(-1600, 0, 800))\u001b0\u001b-1")));

        Assert.Equal("SetVelocity", part.Name);
        Assert.Equal(new Vec3(-100, 50, 0), part.Velocity);
    }

    [Fact]
    public void AnOddlyShapedBoosterIsOnePart()
    {
        var map = new MapModel { Name = "m" };
        var booster = Entity(("classname", "trigger_multiple"), ("OnStartTouch", "!activator,AddOutput,basevelocity 0 0 320,0,-1"));
        map.Entities.Add(booster);
        List<Plane> sides = [new(new Vec3(0, 0, 1), 16), new(new Vec3(0, 0, -1), 0)];
        for (var i = 0; i < 6; i++)
            sides.Add(new(new Vec3(Math.Cos(i * Math.PI / 3), Math.Sin(i * Math.PI / 3), 0), 64));
        map.Brushes.Add(new MapBrush(1, [.. sides.Select(p => new MapSide(p, ""))], 0, booster));

        var (root, _) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: StrafesNetNaming.Plan(map));

        Assert.Equal("Booster", Assert.Single(root.Children.Single(f => f.Name == "Triggers").Children).Name);
    }

    [Fact]
    public void StagedMapsStartAtStageOneAndFinishAtTheLastStage()
    {
        var map = new MapModel { Name = "m" };
        string[] names = ["start_s1_zone", "stage1end_zone", "Start_s2_zone", "Stage2_endZone", "vay_start", "vay_end", "bhop_zone"];
        map.Entities.AddRange(names.Select(n => Entity(("classname", "trigger_multiple"), ("targetname", n))));

        var naming = StrafesNetNaming.Plan(map);

        Assert.Equal(["MapStart", null, null, "MapFinish", "Bonus1Start", "Bonus1Finish", null], map.Entities.Select(naming.Zone));
    }

    [Fact]
    public void ASlantedTriggerIsBoxedAlongItsSlope()
    {
        // A 100-thick slab rising at 45 degrees, with upright ends.
        Vec3[] side = [new(0, 0, 0), new(1000, 0, 1000), new(1000, 0, 1100), new(0, 0, 100)];
        var depth = new Vec3(0, 200, 0);
        List<Polygon> faces = [new(new Vec3(0, -1, 0), [.. side]), new(new Vec3(0, 1, 0), [.. side.Select(v => v + depth)])];
        Vec3[] normals = [new(1, 0, -1), new(1, 0, 0), new(-1, 0, 1), new(-1, 0, 0)];
        for (var i = 0; i < 4; i++)
            faces.Add(new(normals[i].Normalized(), [side[i], side[(i + 1) % 4], side[(i + 1) % 4] + depth, side[i] + depth]));

        var box = PartDecomposer.Enclose(faces);

        // A level box would reach about 707 beyond the slab.
        Assert.InRange(PartDecomposer.Protrusion(faces, [box]), 0, 75);
    }
}
