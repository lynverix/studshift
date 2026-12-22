namespace Studshift.Core.Assets;

/// <summary>
/// The only place Studshift writes. A directory is usable when it is new, empty, or was created by
/// Studshift. Nothing is ever deleted, VMFs are never overwritten, and other files are replaced only
/// when Studshift created them and overwriting was requested.
/// </summary>
public sealed class OutputDirectory
{
    public const string Marker = ".studshift-output";
    private readonly HashSet<string> _owned = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly bool _overwrite;

    public string Root { get; }

    private OutputDirectory(string root, bool overwrite) => (Root, _overwrite) = (root, overwrite);

    public static OutputDirectory Open(string path, bool overwrite = false, params string[] inputs)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        foreach (var input in inputs)
            if (IsWithin(root, Path.GetFullPath(input)))
                throw new IOException($"Output directory '{root}' contains the input '{input}'. Choose a separate directory.");

        var output = new OutputDirectory(root, overwrite);
        var marker = Path.Combine(root, Marker);
        if (File.Exists(marker))
        {
            foreach (var line in File.ReadAllLines(marker)) output._owned.Add(line);
            var foreign = Directory.EnumerateFiles(root, "*.vmf", SearchOption.AllDirectories)
                .FirstOrDefault(f => !output._owned.Contains(output.Key(f)));
            if (foreign != null)
                throw new IOException($"'{foreign}' was not created by Studshift. Choose a directory without your VMF snapshots.");
        }
        else
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException($"Output directory '{root}' is not empty and was not created by Studshift.");
            Directory.CreateDirectory(root);
            using var _ = new FileStream(marker, FileMode.CreateNew);
        }
        return output;
    }

    private static bool IsWithin(string root, string path) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private string Key(string fullPath) => Path.GetRelativePath(Root, fullPath).Replace('\\', '/');

    public string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relative));
        return IsWithin(Root, full) && full.Length > Root.Length ? full
            : throw new IOException($"'{relative}' is outside the output directory.");
    }

    public bool CanWrite(string relative)
    {
        var full = Resolve(relative);
        if (!File.Exists(full)) return true;
        lock (_gate)
            return _overwrite && !full.EndsWith(".vmf", StringComparison.OrdinalIgnoreCase) && _owned.Contains(Key(full));
    }

    public string Write(string relative, byte[] data)
    {
        if (!CanWrite(relative))
            throw new IOException($"Refusing to overwrite '{Resolve(relative)}'." + (_overwrite ? "" : " Use --overwrite."));
        var full = Resolve(relative);
        var exists = File.Exists(full);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        using (var stream = new FileStream(full, exists ? FileMode.Create : FileMode.CreateNew))
            stream.Write(data);
        Claim(full);
        return full;
    }

    /// <summary>Records a file that an external tool created inside this directory.</summary>
    public void Claim(string fullPath)
    {
        lock (_gate)
            if (_owned.Add(Key(fullPath)))
                File.AppendAllLines(Path.Combine(Root, Marker), [Key(fullPath)]);
    }

    /// <summary>"name.ext", or the first "name-N.ext" that can be written.</summary>
    public string FreeName(string relative)
    {
        var candidate = relative;
        for (var n = 2; !CanWrite(candidate); n++)
            candidate = $"{Path.ChangeExtension(relative, null)}-{n}{Path.GetExtension(relative)}";
        return candidate;
    }

    /// <summary>Creates a subdirectory that did not exist before.</summary>
    public string NewSubdirectory(string name)
    {
        var path = Resolve(name);
        for (var n = 2; Path.Exists(path); n++) path = Resolve($"{name}-{n}");
        Directory.CreateDirectory(path);
        return path;
    }
}
