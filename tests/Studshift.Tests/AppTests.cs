using System.Net;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class AppTests
{
    [Fact]
    public void NewlyFlaggedPicturesAreUntickedAndReTickedOnesStay() =>
        Assert.Equal(["mine", "new"], App.Untick(["mine"], ["reticked", "new"], ["reticked"]));

    [Theory]
    [InlineData("textures/kappa/nova_credits.png", true)]
    [InlineData("textures/kappa/peposleep.alpha.png", true)]
    [InlineData("textures/lab/greymetal_labwall_02.png", false)]
    [InlineData("textures/x/nsfw_poster.png", true)]
    [InlineData("textures/x/big_a55.png", true)]
    [InlineData("textures/x/wank2.png", true)]
    [InlineData("textures/glass/cockpit_assembly.png", false)]
    public void PicturesLikelyToCarryLinksStartUnticked(string file, bool flagged) => Assert.Equal(flagged, App.Flagged(file));

    [Fact]
    public void CoverageNamesWhatIsNotPorted()
    {
        static MapEntity Entity(string name) => new([new("classname", name)]);
        var lines = Coverage.Entities([Entity("env_fire"), Entity("env_fire"), Entity("light"), Entity("func_door"), Entity("func_fish_pool")]);
        Assert.Equal(["2 x env_fire: fire is approximated", "1 x func_door: doors do not move", "1 x func_fish_pool: not supported, so it is left out"], lines);
    }

    [Fact]
    public void MeshIdsAreReadOnlyForTheAskedUpload()
    {
        string[] log =
        [
            "x [FLog::CreatorOutput] STUDSHIFT_MESHES 7 11,12",
            "x [FLog::CreatorOutput] STUDSHIFT_MESHES 8 99",
            "x [FLog::CreatorOutput] STUDSHIFT_MESHES 7 12,13\r",
            "x [FLog::Other] STUDSHIFT_MESHES 7 55",
        ];
        Assert.Equal([11L, 12L, 13L], MapUpload.MeshIds(log, 7));
    }

    [Fact]
    public async Task ModerationStopsUploadingAtOnce()
    {
        var tried = 0;
        UploadItem[] items = [new("Image", "a", "a.png", "image/png", [1]), new("Image", "b", "b.png", "image/png", [2])];
        var failures = await MapUpload.RunAsync(items, [], _ => true,
            _ => { tried++; throw new OpenCloudException("403 User is moderated"); }, _ => { });
        Assert.Equal(1, tried);
        Assert.Single(failures);
    }

    [Fact]
    public async Task ThePageNeedsTheKeyInItsAddress()
    {
        var home = Path.Combine(Path.GetTempPath(), "studshift-app-" + Guid.NewGuid().ToString("N"));
        var console = (Console.Out, Console.Error);
        using var stop = new CancellationTokenSource();
        var started = new TaskCompletionSource<string>();
        var server = new App(_ => Task.FromResult(0), home).Serve(null, stop.Token, browser: false, started.SetResult);
        try
        {
            var url = new Uri(await started.Task);
            using var http = new HttpClient();
            var root = url.GetLeftPart(UriPartial.Authority);
            Assert.Contains("<title>Studshift</title>", await http.GetStringAsync(url));
            Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(root + "/state")).StatusCode);
            // The key in the address is not enough to change anything: another page could send that.
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync(root + "/build" + url.Query, null)).StatusCode);

            http.DefaultRequestHeaders.Add("X-Token", url.Query[3..]);
            var bad = await http.PostAsync(root + "/map?name=..%2Fevil.bsp", new ByteArrayContent([1]));
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            (await http.PostAsync(root + "/map?name=surf_x.bsp", new ByteArrayContent([1]))).EnsureSuccessStatusCode();
            Assert.Contains("\"map\":\"surf_x\"", await http.GetStringAsync(root + "/state"));

            foreach (var file in new[] { "visuals/visuals.json", "visuals/materials-v27.json", "collision/surf_x.rbxm", "collision/surf_x.rbxl" })
            {
                var path = Path.Combine(home, "surf_x", file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, [7]);
            }
            var copied = await http.PostAsync(root + "/placepath", null);
            var place = System.Text.Json.JsonSerializer.Deserialize<string>(await copied.Content.ReadAsStringAsync())!;
            Assert.Equal(Path.Combine(home, "surf_x", "places"), Path.GetDirectoryName(place));
            Assert.Equal([7], File.ReadAllBytes(place));
        }
        finally
        {
            stop.Cancel();
            await server;
            Console.SetOut(console.Out);
            Console.SetError(console.Error);
            if (Directory.Exists(home)) Directory.Delete(home, true);
        }
    }
}
