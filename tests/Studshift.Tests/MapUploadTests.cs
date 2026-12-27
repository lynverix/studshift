using System.Text.Json.Nodes;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class MapUploadTests
{
    private static (VisualReport Report, string Folder) Fixture(TempDir temp, int meshes)
    {
        temp.Write("v/textures/a.png", "a");
        temp.Write("v/textures/same.png", "a");
        temp.Write("v/textures/glass.png", "g");
        temp.Write("v/m.bin", new byte[4]);
        var list = Enumerable.Range(0, meshes).Select(i => new VisualMesh($"m_{i}", "mat", 1, [1, 2, 3], [4, 5, 6],
            i == 0 ? "textures/glass.png" : i == 1 ? "textures/same.png" : "textures/a.png", i == 0 ? "BLEND" : "OPAQUE",
            [1, 1, 1], 1, Glass: i == 0)).ToList();
        var json = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0" },
            ["meshes"] = new JsonArray([.. list.Select(m => (JsonNode)new JsonObject
            {
                ["name"] = m.Name,
                ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = new JsonObject(), ["indices"] = 0 }),
            })]),
            ["accessors"] = new JsonArray(new JsonObject { ["bufferView"] = 0 }),
            ["bufferViews"] = new JsonArray(new JsonObject { ["byteOffset"] = 0, ["byteLength"] = 4 }),
        };
        temp.Write("v/m.gltf", json.ToJsonString());
        return (new VisualReport(meshes, meshes, 0, list, [], []), temp.At("v"));
    }

    [Fact]
    public void PlanBundlesMeshesAndSendsEachPictureOnce()
    {
        using var temp = new TempDir();
        var (report, folder) = Fixture(temp, 41);

        var plan = MapUpload.Plan(folder, report, "m", texturedGlass: false);
        Assert.Single(plan.Images);
        Assert.Equal([40, 1], plan.Models.Select(m => m.Meshes.Count));
        Assert.Equal(2, MapUpload.Plan(folder, report, "m", texturedGlass: true).Images.Count);
        Assert.Empty(MapUpload.Plan(folder, report, "m", texturedGlass: false, ["a.png", "same"]).Images);
    }

    [Fact]
    public void LeavingTheSceneryOutKeepsTheOtherFilesTheSame()
    {
        using var temp = new TempDir();
        var (report, folder) = Fixture(temp, 3);
        report.Meshes[2] = report.Meshes[2] with { Name = VisualExport.SceneryPrefix + "sand" };
        File.WriteAllText(Path.Combine(folder, "m.gltf"), File.ReadAllText(Path.Combine(folder, "m.gltf")).Replace("m_2", VisualExport.SceneryPrefix + "sand"));

        var with = MapUpload.Plan(folder, report, "m", texturedGlass: false);
        var without = MapUpload.Plan(folder, report, "m", texturedGlass: false, scenery: false);

        Assert.Equal([2, 1], with.Models.Select(m => m.Meshes.Count));
        Assert.Equal(with.Models[0].Item.Key, Assert.Single(without.Models).Item.Key);
        Assert.DoesNotContain("sky3d", MapUpload.Script("m", without, without.Items.ToDictionary(i => i.Key, _ => 1L)));
    }

    [Fact]
    public async Task UploadsSkipKnownAndDeclinedAssetsAndStopWhenAskedOrFailing()
    {
        var items = Enumerable.Range(0, 8).Select(i => new UploadItem("Image", $"{i}", "f", "image/png", [(byte)i])).ToList();
        var ids = new Dictionary<string, long> { [items[0].Key] = 5 };
        var sent = new List<string>();
        var failures = await MapUpload.RunAsync(items, ids, i => i.Label != "1",
            i => { sent.Add(i.Label); return i.Label == "2" ? Task.FromResult(9L) : throw new OpenCloudException("no"); }, _ => { });

        Assert.Equal(["2", "3", "4", "5"], sent);
        Assert.Equal(3, failures.Count);
        Assert.Equal(9, ids[items[2].Key]);

        sent.Clear();
        await MapUpload.RunAsync(items, ids, _ => null, i => { sent.Add(i.Label); return Task.FromResult(1L); }, _ => { });
        Assert.Empty(sent);
    }

    [Fact]
    public void AskingCanRenameAnAssetBeforeItIsSent()
    {
        var item = new UploadItem("Image", "textures/kappa/x.alpha.png", "x.alpha.png", "image/png", [1]);
        (UploadAnswer, string) Ask(params string?[] input)
        {
            var lines = new Queue<string?>(input);
            return MapUpload.Ask(item, lines.Dequeue, _ => { });
        }

        Assert.Equal((UploadAnswer.Yes, "x.alpha"), Ask("y"));
        Assert.Equal((UploadAnswer.Yes, "sleepy frog"), Ask("r", " sleepy frog ", "y"));
        Assert.Equal((UploadAnswer.No, "x.alpha"), Ask("r", "", "what", "n"));
        Assert.Equal(UploadAnswer.All, Ask("a").Item1);
        Assert.Equal(UploadAnswer.Quit, Ask((string?)null).Item1);
    }

    [Fact]
    public void ScriptPlacesMeshesAndKeepsCollisionVisibleWhenSomethingIsMissing()
    {
        using var temp = new TempDir();
        var (report, folder) = Fixture(temp, 41);
        var plan = MapUpload.Plan(folder, report, "surf_x\"]", texturedGlass: false);
        var ids = plan.Items.Select((item, i) => (item.Key, Id: 100L + i)).ToDictionary(x => x.Key, x => x.Id);

        var script = MapUpload.Script("surf_x\"]", plan, ids);
        Assert.Contains("FindFirstChild(\"surf_x\\\"]\")", script);
        Assert.Contains("[\"m_0\"] = {1,2,3,0,1,1,1,0,\"BLEND\",true,4,5,6,false,false},", script);
        Assert.Contains("[\"m_2\"] = {1,2,3,100,1,1,1,0,\"OPAQUE\",false,4,5,6,false,false},", script);
        Assert.Contains("for _, id in { 101, 102 } do", script);
        Assert.Contains("missing == 0 and true", script);
        Assert.Contains("part.Size = size", script);
        // Parts that look alike share one SurfaceAppearance, so Studio builds one texture pack for them.
        Assert.Contains("local copy = surfaces[key]:Clone()", script);
        // The mesh IDs end up in the Studio log, for --open-use --mesh-ids.
        Assert.Contains("STUDSHIFT_MESHES", script);
        Assert.Contains("part.CFrame = origin * CFrame.new(x, y, z) * turn", script);
        Assert.Contains("copy.CFrame = origin * CFrame.new(table.unpack(c, 1, 12)) * turn", script);

        ids.Remove(plan.Models[1].Item.Key);
        Assert.Contains("missing == 0 and false", MapUpload.Script("m", plan, ids));
    }
}
