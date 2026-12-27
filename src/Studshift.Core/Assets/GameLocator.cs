using Microsoft.Win32;
using Studshift.Core.Formats;

namespace Studshift.Core.Assets;

public static class GameLocator
{
    public static IEnumerable<string> SteamRoots()
    {
        if (!OperatingSystem.IsWindows()) yield break;
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string path)
            yield return Path.GetFullPath(path);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
    }

    public static IEnumerable<string> Libraries(string steamRoot)
    {
        yield return steamRoot;
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        var folders = KeyValues.Parse(File.ReadAllText(vdf)).Child("libraryfolders");
        foreach (var folder in folders?.Children ?? [])
            if (folder.Get("path") is { } path)
                yield return Path.GetFullPath(path.Replace(@"\\", @"\"));
    }

    /// <summary>CS:S install roots (the directory containing cstrike/).</summary>
    public static IReadOnlyList<string> FindCounterStrikeSource() =>
        [.. SteamRoots().Where(Directory.Exists).SelectMany(Libraries)
            .Select(l => Path.Combine(l, "steamapps", "common", "Counter-Strike Source"))
            .Where(IsCounterStrikeSource)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The csgo folder of an old CS:GO install. Counter-Strike 2 keeps its files in another format and place.</summary>
    public static string? FindGlobalOffensive() =>
        SteamRoots().Where(Directory.Exists).SelectMany(Libraries)
            .SelectMany(l => new[] { "Counter-Strike Global Offensive", "csgo legacy" }.Select(n => Path.Combine(l, "steamapps", "common", n, "csgo")))
            .FirstOrDefault(d => File.Exists(Path.Combine(d, "pak01_dir.vpk")));

    public static bool IsCounterStrikeSource(string root) => File.Exists(Path.Combine(root, "cstrike", "gameinfo.txt"));

    /// <summary>Accepts the install root or its cstrike folder; falls back to auto-detection.</summary>
    public static string? Resolve(string? manual)
    {
        if (manual is null) return FindCounterStrikeSource().FirstOrDefault();
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(manual));
        if (IsCounterStrikeSource(full)) return full;
        if (Path.GetDirectoryName(full) is { } parent && IsCounterStrikeSource(parent)) return parent;
        throw new DirectoryNotFoundException($"Not a Counter-Strike: Source directory: {manual}");
    }
}
