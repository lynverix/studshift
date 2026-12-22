using System.Xml.Linq;

namespace Studshift.Tests;

public class StudioTestTests
{
    [Fact]
    public void CliWritesLanesMeshesAndNoScripts()
    {
        using var temp = new TempDir();
        var (code, output) = Env.Cli("studio-test", "--output", temp.At("out"));
        Assert.True(code == 0, output);
        Assert.True(File.Exists(temp.At("out", "ramp.obj")));
        var xml = XDocument.Load(temp.At("out", "StudshiftStudioTest.rbxmx"));
        var names = xml.Descendants("string").Where(e => e.Attribute("name")?.Value == "Name").Select(e => e.Value).ToList();
        foreach (var lane in new[] { "A_Wedge", "B_Shell", "C_EightSegments", "D_Mitred", "E_MeshPart" })
            Assert.Contains(lane, names);
        Assert.DoesNotContain(xml.Descendants("Item"), i => i.Attribute("class")!.Value.Contains("Script"));
        Assert.Equal(5, xml.Descendants("bool").Count(e => e.Attribute("name")?.Value == "Anchored" && e.Value == "false"));
    }
}
