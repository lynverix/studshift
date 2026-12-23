using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class NameAndCourseTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    [Theory]
    [InlineData("models/surf_fuckwyh/puffin2.mdl", "models/surf_****wyh/puffin2.mdl")]
    [InlineData("SHIT_wall", "****_wall")]
    [InlineData("glass_classname_cockpit", "glass_classname_cockpit")]
    public void RudeWordsAreCensoredInNames(string name, string expected) => Assert.Equal(expected, NameFilter.Clean(name));

    [Fact]
    public void WrittenModelsCarryNoRudeNames()
    {
        var root = new RobloxInstance("Model", "fuck");
        root.Attributes.Add(new("Source_model", "shit.mdl"));
        var binary = new MemoryStream();
        var xml = new MemoryStream();
        RobloxBinaryWriter.Write(binary, root);
        RobloxModelWriter.Write(xml, root);
        var attributes = RobloxModelWriter.SerializeAttributes(root.Attributes);

        foreach (var bytes in new[] { binary.ToArray(), xml.ToArray(), attributes })
        {
            var text = System.Text.Encoding.Latin1.GetString(bytes);
            Assert.DoesNotContain("fuck", text);
            Assert.DoesNotContain("shit", text);
        }
    }

    [Fact]
    public void StagesAndNamedCoursesGetZones()
    {
        var map = new MapModel { Name = "m" };
        string[] names = ["s1_startzone", "s2_startzone", "map_endzone", "puffin_startzone", "puffin_endzone",
            "nutwoomy_b2_startzone", "nutwoomy_b2_endzone", "TaiiKii_Bonus_Startzone", "TaiiKii_Bonus_Endzone", "nojump_zone", "lonely_startzone"];
        map.Entities.AddRange(names.Select(n => Entity(("classname", "trigger_multiple"), ("targetname", n))));

        var naming = StrafesNetNaming.Plan(map);

        Assert.Equal(["MapStart", null, "MapFinish", "Bonus1Start", "Bonus1Finish", "Bonus2Start", "Bonus2Finish",
            "Bonus3Start", "Bonus3Finish", null, null], map.Entities.Select(naming.Zone));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("1", false)]
    public void TeleportsFilteredByPlayerNameOnlyFireWhenTheyAlwaysWould(string negated, bool conditional)
    {
        var teleport = Entity(("classname", "trigger_teleport"), ("target", "d"), ("filtername", "f"));
        var map = new MapModel { Name = "m" };
        map.Entities.AddRange([teleport, Entity(("classname", "info_teleport_destination"), ("targetname", "d")),
            Entity(("classname", "filter_activator_name"), ("targetname", "f"), ("filtername", "boosted"), ("Negated", negated))]);
        if (negated == "0") map.Entities.Add(Entity(("classname", "trigger_multiple"), ("OnStartTouch", "!activator,AddOutput,targetname boosted,0,-1")));
        var cube = Studshift.Core.Formats.Vmf.Parse(Fixtures.CubeVmf(), "c").Brushes[0].Sides;
        map.Brushes.Add(new MapBrush(1, cube, 0, teleport));

        Assert.Equal(conditional, StrafesNetNaming.Plan(map).IsConditional(teleport));
    }
}
