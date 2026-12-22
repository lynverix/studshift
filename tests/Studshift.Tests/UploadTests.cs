using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class UploadTests
{
    private sealed class Fake(params (HttpStatusCode Code, string Body)[] replies) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Code, string Body)> _replies = new(replies);
        public List<(string Url, string? Key, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var key = request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
            Requests.Add((request.RequestUri!.ToString(), key, body));
            var (code, text) = _replies.Dequeue();
            return new HttpResponseMessage(code) { Content = new StringContent(text) };
        }
    }

    private static OpenCloud Client(Fake fake) => new(new HttpClient(fake), "SECRET", TimeSpan.Zero);

    [Fact]
    public async Task FindsTheOwnerAndWaitsForTheAssetId()
    {
        var fake = new Fake(
            (HttpStatusCode.OK, "{\"authorizedUserId\":42}"),
            (HttpStatusCode.OK, "{\"path\":\"operations/abc\",\"done\":false}"),
            (HttpStatusCode.OK, "{\"path\":\"operations/abc\",\"done\":true,\"response\":{\"assetId\":\"777\"}}"));
        var cloud = Client(fake);
        var user = await cloud.UserIdAsync();
        var asset = await cloud.UploadAsync("Image", "n", "n.png", "image/png", "pixels"u8.ToArray(), user);

        Assert.Equal((42, 777), (user, asset));
        Assert.All(fake.Requests, r => Assert.StartsWith("https://apis.roblox.com/", r.Url));
        Assert.Contains("\"userId\":\"42\"", fake.Requests[1].Body);
        Assert.Equal("https://apis.roblox.com/assets/v1/operations/abc", fake.Requests[2].Url);
        Assert.Equal("SECRET", fake.Requests[2].Key);
    }

    [Fact]
    public async Task ErrorsNeverRepeatTheKey()
    {
        var error = await Assert.ThrowsAsync<OpenCloudException>(() =>
            Client(new Fake((HttpStatusCode.Forbidden, "bad key SECRET"))).UserIdAsync());
        Assert.DoesNotContain("SECRET", error.Message);
        Assert.Contains("403", error.Message);
    }

    [Fact]
    public async Task OpenUseSendsFiftyAtATimeAndReportsRefusals()
    {
        var fake = new Fake(
            (HttpStatusCode.OK, "{\"results\":[{\"assetId\":\"7\"}],\"hasMore\":true,\"nextPageToken\":\"n\"}"),
            (HttpStatusCode.OK, "{\"results\":[{\"assetId\":8}]}"),
            (HttpStatusCode.OK, "{\"successAssetIds\":[],\"errors\":[]}"),
            (HttpStatusCode.OK, "{\"errors\":[{\"assetId\":51,\"code\":\"AssetNotFound\"}]}"));
        var cloud = Client(fake);

        Assert.Equal([7L, 8L], await cloud.DependenciesAsync(5));
        Assert.Contains("\"pageToken\":\"n\"", fake.Requests[1].Body);
        var refused = await cloud.OpenUseAsync(Enumerable.Range(1, 51).Select(i => (long)i));
        Assert.Equal(["51: AssetNotFound"], refused);
        Assert.Equal(50, JsonNode.Parse(fake.Requests[2].Body)!["requests"]!.AsArray().Count);
        Assert.Equal("All", JsonNode.Parse(fake.Requests[3].Body)!["subjectType"]!.GetValue<string>());
    }

    [Fact]
    public void GlbHoldsOnlyTheChosenMeshWithoutTextures()
    {
        var bin = Enumerable.Range(0, 24).Select(i => (byte)i).ToArray();
        var gltf = JsonNode.Parse("""
            {"asset":{"version":"2.0"},
             "meshes":[{"name":"a","primitives":[{"attributes":{"POSITION":0},"indices":0,"material":0}]},
                       {"name":"b","primitives":[{"attributes":{"POSITION":1},"indices":2,"material":0}]}],
             "accessors":[{"bufferView":0},{"bufferView":1},{"bufferView":2}],
             "bufferViews":[{"byteOffset":0,"byteLength":8},{"byteOffset":8,"byteLength":12},{"byteOffset":20,"byteLength":4}]}
            """)!;
        var glb = Glb.Extract(gltf, bin, ["b"]);

        Assert.Equal(glb.Length, BitConverter.ToInt32(glb, 8));
        var jsonLength = BitConverter.ToInt32(glb, 12);
        var json = JsonNode.Parse(Encoding.UTF8.GetString(glb, 20, jsonLength))!;
        Assert.Equal("b", Assert.Single(json["meshes"]!.AsArray())!["name"]!.GetValue<string>());
        Assert.Null(json["images"]);
        Assert.Equal(bin[8..24], glb[(20 + jsonLength + 8)..]);
    }
}
