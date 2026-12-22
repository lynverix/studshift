using System.Text.Json;
using System.Xml.Linq;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class PipelineTests
{
    private static MapEntity Entity(params (string Key, string Value)[] p) =>
        new([.. p.Select(x => KeyValuePair.Create(x.Key, x.Value))]);

    private static MapModel TeleportMap(params string[] targets) => TeleportMapAt(4000, targets);

    private static MapModel TeleportMapAt(int x, params string[] targets)
    {
        var map = new MapModel { Name = "surf_test" };
        map.Entities.Add(Entity(("classname", "info_player_terrorist"), ("origin", "0 0 64")));
        foreach (var (target, i) in targets.Select((t, i) => (t, i)))
        {
            var trigger = Entity(("classname", "trigger_teleport"), ("target", target));
            map.Entities.Add(trigger);
            map.Entities.Add(Entity(("classname", "info_teleport_destination"), ("targetname", target), ("origin", $"{x} 0 0"), ("angles", "0 90 0")));
            var cube = Core.Formats.Vmf.Parse(Fixtures.CubeVmf("tools/toolstrigger"), "c").Brushes[0];
            map.Brushes.Add(cube with { Id = i + 10, Entity = trigger });
        }
        return map;
    }

    [Fact]
    public void NamingUsesStageNumbersAndReportsGuesses()
    {
        var map = TeleportMap("s2", "stage_3", "bonus_1", "secret");
        var plan = StrafesNetNaming.Plan(map);
        Assert.Equal((2, 3), (plan.Mapping["s2"], plan.Mapping["stage_3"]));
        Assert.Equal((5, 4), (plan.Mapping["bonus_1"], plan.Mapping["secret"]));
        Assert.Equal([1, 2, 3, 4, 5], plan.Spawns.Select(s => s.Number).Order());
        Assert.Equal(3, plan.Spawns.Count(s => s.Guessed));
        Assert.Equal("Trigger2", plan.TriggerName(map.Brushes[0].Entity));

        var edited = StrafesNetNaming.Plan(map, new Dictionary<string, int> { ["secret"] = 2 });
        Assert.Equal(2, edited.Mapping["secret"]);
        Assert.Single(edited.Spawns, s => s.Number == 2);
    }

    [Fact]
    public void DestinationBesideThePlayerStartIsSpawnOne()
    {
        // The player start is at x = 0.
        var map = TeleportMapAt(160, "map_tele");
        var plan = StrafesNetNaming.Plan(map);
        Assert.Equal(1, plan.Mapping["map_tele"]);
        Assert.Equal("Trigger1", plan.TriggerName(map.Brushes[0].Entity));
        Assert.Equal("map_tele", Assert.Single(plan.Spawns).Source);
    }

    [Fact]
    public void NamesAreAppliedOnlyWhenRequested()
    {
        var map = TeleportMap("s2");
        var ramp = new MapBrush(1,
        [
            new(new Plane(new Vec3(0, -1, 0), 0), "a"), new(new Plane(new Vec3(-1, 0, 0), 0), "a"), new(new Plane(new Vec3(0, 0, -1), 0), "a"),
            new(new Plane(new Vec3(1, 0, 0), 64), "a"), new(new Plane(new Vec3(0, 0.8, 0.6), 48), "a"),
        ], 0, null);
        map.Brushes.Add(ramp);
        List<string> Names(StrafesNetNaming? naming)
        {
            var stream = new MemoryStream();
            RobloxModelWriter.Write(stream, CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16), naming: naming).Root);
            stream.Position = 0;
            var xml = XDocument.Load(stream);
            Assert.DoesNotContain(xml.Descendants("Item"), i => i.Attribute("class")!.Value.Contains("Script"));
            return [.. xml.Descendants("string").Where(e => e.Attribute("name")?.Value == "Name").Select(e => e.Value)];
        }

        Assert.DoesNotContain(Names(null), n => n is "Surf" or "Trigger2" or "Spawn2");
        var named = Names(StrafesNetNaming.Plan(map));
        Assert.Contains("Surf", named);
        Assert.Contains("Trigger2", named);
        Assert.Contains("Spawn1", named);
        Assert.Contains("Spawn2", named);
    }

    [Fact]
    public void RecoveredEntitiesComeFromTheVmfOnlyWhenTheBspLacksTheClass()
    {
        var bsp = new MapModel { Name = "b" };
        bsp.Entities.Add(Entity(("classname", "light")));
        var vmf = Core.Formats.Vmf.Parse("""
            entity { "classname" "light" }
            entity { "classname" "prop_static" "model" "a.mdl" }
            """, "v");
        Assert.Equal(1, MapModel.AddRecoveredEntities(bsp, vmf));
        Assert.Equal(["light", "prop_static"], bsp.Entities.Select(e => e.ClassName));
    }

    [BspSourceFact]
    public void BspConversionUsesTheVmfAndWritesOneModelPerScale()
    {
        using var temp = new TempDir();
        var (code, output) = Env.Cli("convert", Env.Map("de_dust2"), "--output", temp.At("out"), "--scale", "1/16,1/10");
        Assert.True(code == 0, output);
        foreach (var label in new[] { "1-16", "1-10" })
        {
            Assert.True(File.Exists(temp.At("out", $"de_dust2.scale-{label}.rbxmx")), output);
            using var report = JsonDocument.Parse(File.ReadAllText(temp.At("out", $"conversion-report.scale-{label}.json")));
            Assert.True(report.RootElement.GetProperty("Sources").GetProperty("VmfEntities").GetInt32() >= 321);
        }
        Assert.Single(Directory.GetFiles(temp.At("out"), "*.vmf", SearchOption.AllDirectories));
    }

    [BspSourceFact]
    public void SpawnFileIsNeverOverwritten()
    {
        using var temp = new TempDir();
        string[] args = ["convert", temp.Write("in/a.vmf", Fixtures.CubeVmf()), "--output", temp.At("out"), "--strafesnet-names"];
        Assert.Equal(0, Env.Cli(args).Code);
        File.WriteAllText(temp.At("out", "spawns.json"), "{ \"mine\": 7 }");
        var (code, output) = Env.Cli([.. args, "--overwrite", "--spawns", temp.At("out", "spawns.json")]);
        Assert.True(code == 0, output);
        Assert.Equal("{ \"mine\": 7 }", File.ReadAllText(temp.At("out", "spawns.json")));
        Assert.True(File.Exists(temp.At("out", "spawns-2.json")));
    }
}
