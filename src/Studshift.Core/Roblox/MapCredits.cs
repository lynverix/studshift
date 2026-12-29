using System.Text.Json;
using System.Text.RegularExpressions;

namespace Studshift.Core.Roblox;

public sealed record MapCredit(string Creator, string Source);

/// <summary>Who made a map, looked up by its file name: KSF's page for it first, then Momentum Mod.</summary>
public static partial class MapCredits
{
    /// <summary>The map's title as StrafesNET writes it: "surf_sky_city_ksf" is "Sky City".</summary>
    public static string DisplayName(string map) => string.Join(' ', BaseName(map).Split('_', StringSplitOptions.RemoveEmptyEntries)
        .Skip(map.StartsWith("surf_", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
        .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    /// <summary>One name, "A &amp; B", or "A, B, &amp; C".</summary>
    public static string Join(IReadOnlyList<string> names) => names.Count < 3
        ? string.Join(" & ", names)
        : $"{string.Join(", ", names.SkipLast(1))}, & {names[^1]}";

    // Without the suffix a server's own version of a map carries.
    private static string BaseName(string map) => map.EndsWith("_ksf", StringComparison.OrdinalIgnoreCase) ? map[..^4] : map;

    public static async Task<MapCredit?> FindAsync(HttpClient http, string map, CancellationToken cancel = default)
    {
        var name = BaseName(map).ToLowerInvariant();
        foreach (var page in new[] { name, name + "_ksf" })
            if (FromKsf(await Get($"https://ksf.surf/maps/{Uri.EscapeDataString(page)}")) is { } listed)
                return new(listed, "KSF");
        var found = FromMomentum(await Get($"https://api.momentum-mod.org/v1/maps?search={Uri.EscapeDataString(name)}&take=100&expand=credits"), name);
        return found is null ? null : new(found, "Momentum Mod");

        async Task<string> Get(string url)
        {
            using var reply = await http.GetAsync(url, cancel);
            return reply.IsSuccessStatusCode ? await reply.Content.ReadAsStringAsync(cancel) : "";
        }
    }

    /// <summary>The mappers after "made by" on a KSF map page, whose data sits in escaped strings inside the page.</summary>
    public static string? FromKsf(string page)
    {
        var text = page.Replace("\\\"", "\"").Replace("\\\\", "\\");
        var at = text.IndexOf("made by", StringComparison.Ordinal);
        if (at < 0) return null;
        var names = Mapper().Matches(text[at..]).Select(m => JsonSerializer.Deserialize<string>($"\"{m.Groups[1].Value}\"")!).Distinct().ToList();
        return names.Count > 0 ? Join(names) : null;
    }

    /// <summary>The authors of the map with exactly this name in a Momentum Mod search reply.</summary>
    public static string? FromMomentum(string reply, string map)
    {
        if (reply.Length == 0) return null;
        using var json = JsonDocument.Parse(reply);
        var names = json.RootElement.GetProperty("data").EnumerateArray()
            .Where(m => map.Equals(m.GetProperty("name").GetString(), StringComparison.OrdinalIgnoreCase) && m.TryGetProperty("credits", out _))
            .SelectMany(m => m.GetProperty("credits").EnumerateArray())
            // Type 0 is an author; the others are contributors, testers and thanks.
            .Where(c => c.GetProperty("type").GetInt32() == 0 && c.TryGetProperty("user", out _))
            .Select(c => c.GetProperty("user").GetProperty("alias").GetString()!.Trim()).Distinct().ToList();
        return names.Count > 0 ? Join(names) : null;
    }

    [GeneratedRegex(@"""mapper-\d+""[^}]*?""children"":""((?:[^""\\]|\\.)*)""")]
    private static partial Regex Mapper();
}
