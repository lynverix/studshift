using Studshift.Core.Formats;

namespace Studshift.Core.Assets;

public sealed record Asset(string Path, byte[] Data, string Source);

/// <summary>Case-insensitive layered lookup. The first mount that has a path wins.</summary>
public sealed class AssetFileSystem : IDisposable
{
    private readonly List<(string Source, Dictionary<string, Func<byte[]>> Files)> _mounts = [];

    public static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    public bool Contains(string path) => _mounts.Any(m => m.Files.ContainsKey(Normalize(path)));

    /// <summary>Every path that starts and ends like this, in mount order.</summary>
    public IEnumerable<string> List(string start, string end) => _mounts.SelectMany(m => m.Files.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(p => p.StartsWith(start, StringComparison.OrdinalIgnoreCase) && p.EndsWith(end, StringComparison.OrdinalIgnoreCase));

    public Asset? TryRead(string path)
    {
        var key = Normalize(path);
        foreach (var (source, files) in _mounts)
            if (files.TryGetValue(key, out var read))
                return new Asset(key, read(), source);
        return null;
    }

    /// <summary>Indexes a directory; <paramref name="folder"/> limits it to one subfolder while keeping root-relative paths.</summary>
    public void MountDirectory(string root, string folder = "")
    {
        var directory = Path.Combine(root, folder);
        if (!Directory.Exists(directory)) return;
        var files = NewIndex();
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            files.TryAdd(Normalize(Path.GetRelativePath(root, file)), () => File.ReadAllBytes(file));
        _mounts.Add((directory, files));
    }

    public void MountVpk(string directoryFile)
    {
        var vpk = Vpk.Open(directoryFile);
        var files = NewIndex();
        foreach (var entry in vpk.Entries.Values) files[entry.Path] = () => vpk.Read(entry);
        _mounts.Add((directoryFile, files));
    }

    public void MountZip(byte[] zip, string source)
    {
        var archive = new PakZip(zip);
        var files = NewIndex();
        foreach (var entry in archive.Entries) files.TryAdd(Normalize(entry.Path), () => archive.Read(entry));
        _mounts.Add((source, files));
    }

    /// <summary>Mounts in priority order: map pakfile, user directories, CS:GO content for its maps, then CS:S content.</summary>
    public static AssetFileSystem ForCounterStrikeSource(string? gameRoot, IEnumerable<string>? extraDirectories = null, byte[]? pakfile = null, bool globalOffensive = false)
    {
        var fs = new AssetFileSystem();
        if (pakfile is { Length: > 0 }) fs.MountZip(pakfile, "bsp pakfile");
        foreach (var dir in extraDirectories ?? [])
        {
            fs.MountDirectory(Path.GetFullPath(dir));
            if (Directory.Exists(dir))
                foreach (var vpk in Directory.GetFiles(dir, "*_dir.vpk").Order(StringComparer.OrdinalIgnoreCase)) fs.MountVpk(vpk);
        }
        if (globalOffensive && GameLocator.FindGlobalOffensive() is { } csgo)
        {
            foreach (var content in new[] { "materials", "models", "particles" }) fs.MountDirectory(csgo, content);
            fs.MountVpk(Path.Combine(csgo, "pak01_dir.vpk"));
        }
        if (gameRoot is null) return fs;

        var custom = Path.Combine(gameRoot, "cstrike", "custom");
        if (Directory.Exists(custom))
            foreach (var entry in Directory.EnumerateFileSystemEntries(custom).Order(StringComparer.OrdinalIgnoreCase))
                if (Directory.Exists(entry)) fs.MountDirectory(entry);
                else if (entry.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase)) fs.MountVpk(entry);

        foreach (var game in new[] { "cstrike", "hl2", "platform" })
        {
            var dir = Path.Combine(gameRoot, game);
            if (!Directory.Exists(dir)) continue;
            foreach (var content in new[] { "materials", "models", "particles" })
            {
                fs.MountDirectory(dir, content);
                fs.MountDirectory(Path.Combine(dir, "download"), content);
            }
            foreach (var vpk in Directory.GetFiles(dir, "*_dir.vpk").Order(StringComparer.OrdinalIgnoreCase))
                fs.MountVpk(vpk);
        }
        return fs;
    }

    private static Dictionary<string, Func<byte[]>> NewIndex() => new(StringComparer.OrdinalIgnoreCase);

    public void Dispose() => _mounts.Clear();
}
