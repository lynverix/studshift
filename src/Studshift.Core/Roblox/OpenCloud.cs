using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Studshift.Core.Roblox;

public sealed class OpenCloudException(string message) : Exception(message);

/// <summary>
/// The few Open Cloud calls Studshift needs. The key is sent only to apis.roblox.com and never
/// appears in messages; give it a handler that does not follow redirects.
/// </summary>
public sealed class OpenCloud(HttpClient http, string apiKey, TimeSpan? pollDelay = null)
{
    public const string KeyVariable = "STUDSHIFT_ROBLOX_API_KEY";
    private const string Api = "https://apis.roblox.com/";

    public static string ReadKey() =>
        (Environment.GetEnvironmentVariable(KeyVariable)
            // Set after this process's parent started: read the stored user variable.
            ?? (OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.User) : null))
        is { Length: > 0 } key ? key.Trim() : throw new OpenCloudException($"Set the {KeyVariable} environment variable.");

    /// <summary>The user who owns the key; uploads go to that account.</summary>
    public async Task<long> UserIdAsync(CancellationToken cancel = default)
    {
        var info = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, Api + "api-keys/v1/introspect")
        {
            Content = JsonContent.Create(new { apiKey }),
        }, cancel);
        return info.TryGetProperty("authorizedUserId", out var id) && Number(id) is { } user ? user
            : throw new OpenCloudException("Roblox did not say which user owns this key.");
    }

    /// <summary>Creates an asset and waits until Roblox reports its ID.</summary>
    public async Task<long> UploadAsync(
        string assetType, string name, string fileName, string contentType, byte[] data, long userId,
        CancellationToken cancel = default)
    {
        var description = JsonSerializer.Serialize(new
        {
            assetType,
            displayName = name.Length > 50 ? name[..50] : name,
            description = "Uploaded by Studshift",
            creationContext = new { creator = new { userId = userId.ToString() } },
        });
        var operation = await SendAsync(() =>
        {
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            var request = Authorized(HttpMethod.Post, "assets/v1/assets");
            request.Content = new MultipartFormDataContent
            {
                { new StringContent(description), "request" },
                { file, "fileContent", fileName },
            };
            return request;
        }, cancel);
        var path = operation.GetProperty("path").GetString()!;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (operation.TryGetProperty("done", out var done) && done.GetBoolean())
                return operation.TryGetProperty("response", out var response)
                    && response.TryGetProperty("assetId", out var id) && Number(id) is { } asset ? asset
                    : throw new OpenCloudException($"Upload of {name} failed: {operation}");
            await Task.Delay(pollDelay ?? TimeSpan.FromSeconds(2), cancel);
            operation = await SendAsync(() => Authorized(HttpMethod.Get, "assets/v1/" + path), cancel);
        }
        throw new OpenCloudException($"Upload of {name} did not finish; check {path} later.");
    }

    /// <summary>The assets another asset is made of, such as the meshes inside a model. Needs asset-permissions:read.</summary>
    public async Task<List<long>> DependenciesAsync(long assetId, CancellationToken cancel = default)
    {
        var result = new List<long>();
        string? page = null;
        do
        {
            var body = new JsonObject { ["sourceAssetIdentifier"] = new JsonObject { ["sourceAssetId"] = assetId }, ["pageSize"] = 500 };
            if (page != null) body["pageToken"] = page;
            var reply = await SendAsync(() => Json(HttpMethod.Post, "creator-asset-tooling-api/v1/dependencies", body), cancel);
            result.AddRange(reply.GetProperty("results").EnumerateArray().Select(r => Number(r.GetProperty("assetId"))!.Value));
            page = reply.TryGetProperty("nextPageToken", out var next) ? next.GetString() : null;
        } while (!string.IsNullOrEmpty(page));
        return result;
    }

    /// <summary>
    /// Lets everyone use these images and meshes. Roblox cannot undo this. Needs asset-permissions:write.
    /// Returns what Roblox refused.
    /// </summary>
    public async Task<List<string>> OpenUseAsync(IEnumerable<long> assetIds, CancellationToken cancel = default)
    {
        var refused = new List<string>();
        foreach (var batch in assetIds.Distinct().Chunk(50))
        {
            var body = new JsonObject
            {
                ["subjectType"] = "All",
                ["action"] = "Use",
                ["requests"] = new JsonArray([.. batch.Select(id => (JsonNode)new JsonObject { ["assetId"] = id })]),
            };
            var reply = await SendAsync(() => Json(HttpMethod.Patch, "asset-permissions-api/v1/assets/permissions", body), cancel);
            if (reply.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
                refused.AddRange(errors.EnumerateArray().Select(e => $"{e.GetProperty("assetId")}: {e.GetProperty("code")}"));
        }
        return refused;
    }

    private HttpRequestMessage Json(HttpMethod method, string path, JsonNode body)
    {
        var request = Authorized(method, path);
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return request;
    }

    private static long? Number(JsonElement e) =>
        e.ValueKind == JsonValueKind.Number ? e.GetInt64() : long.TryParse(e.GetString(), out var n) ? n : null;

    private HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, Api + path);
        request.Headers.Add("x-api-key", apiKey);
        return request;
    }

    private async Task<JsonElement> SendAsync(Func<HttpRequestMessage> create, CancellationToken cancel)
    {
        var request = create();
        var response = await http.SendAsync(request, cancel);
        // Only "too many requests" is safe to repeat: nothing was created.
        for (var retry = 0; (int)response.StatusCode == 429 && retry < 6; retry++)
        {
            await Task.Delay(pollDelay ?? response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(15), cancel);
            response.Dispose();
            response = await http.SendAsync(request = create(), cancel);
        }
        using var _ = response;
        var text = await response.Content.ReadAsStringAsync(cancel);
        if (!response.IsSuccessStatusCode)
            throw new OpenCloudException(
                $"Roblox answered {(int)response.StatusCode} to {request.RequestUri!.AbsolutePath}: {text.Replace(apiKey, "***")}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
