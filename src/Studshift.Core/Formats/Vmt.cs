using Studshift.Core.Assets;

namespace Studshift.Core.Formats;

public sealed record Vmt(string Shader, IReadOnlyDictionary<string, string> Parameters, IReadOnlyList<string> Includes)
{
    private static readonly string[] TextureKeys =
    [
        "$basetexture", "$basetexture2", "$bumpmap", "$bumpmap2", "$normalmap", "$detail", "$envmapmask",
        "$selfillummask", "$phongexponenttexture", "$lightwarptexture", "$blendmodulatetexture", "$dudvmap",
        "$hdrbasetexture", "$hdrcompressedtexture",
    ];

    public string? Get(string key) => Parameters.GetValueOrDefault(key);
    public bool IsSet(string key) => Get(key) is { } v && v is not ("0" or "");
    public bool Translucent => IsSet("$translucent");
    public bool AlphaTest => IsSet("$alphatest");
    public bool SelfIllum => IsSet("$selfillum");
    public string? SurfaceProperty => Get("$surfaceprop");

    /// <summary>What this material does beyond showing one picture, and what Roblox gets instead. Empty for a plain one.</summary>
    public List<string> Notes(string text, Func<string, bool> exists)
    {
        var notes = new List<string>();
        var water = Shader.Equals("water", StringComparison.OrdinalIgnoreCase) || IsSet("%compilewater");
        var refract = Shader.Equals("refract", StringComparison.OrdinalIgnoreCase);
        if (Get("$basetexture") is { } reference)
        {
            if (!exists(TexturePath(reference))) notes.Add($"Its picture {TexturePath(reference)} is missing: flat colour.");
        }
        else if (!water && !refract) notes.Add(Get("$color") is null ? "Has no picture: flat colour." : "Plain colour with no picture: reproduced.");
        if (water) notes.Add("Water: see-through colour. No waves or reflections.");
        if (refract) notes.Add("Refracting glass: tinted see-through. No distortion.");
        if (IsSet("$additive")) notes.Add("Additive light: dark areas are made see-through to imitate it.");
        if (SelfIllum) notes.Add("Glows in CS:S: the picture shows, the glow does not.");
        if (Shader.Equals("unlitgeneric", StringComparison.OrdinalIgnoreCase)) notes.Add("Ignores lighting in CS:S: Roblox lights it normally.");
        if (Shader.Equals("modulate", StringComparison.OrdinalIgnoreCase)) notes.Add("Darkens what is behind it: not reproduced.");
        if (Get("$basetexture2") != null) notes.Add("Blends two pictures: only the first is used.");
        if (text.Contains("animatedtexture", StringComparison.OrdinalIgnoreCase)) notes.Add("Animated: first frame only.");
        if (text.Contains("texturescroll", StringComparison.OrdinalIgnoreCase)) notes.Add("Scrolling: stays still.");
        return notes;
    }

    /// <summary>Texture references as asset paths ("materials/….vtf").</summary>
    public IEnumerable<(string Parameter, string Path)> Textures() =>
        from key in TextureKeys
        let value = Get(key)
        where value is not null && !value.Equals("env_cubemap", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("_rt_")
        select (key, TexturePath(value));

    public static string TexturePath(string reference)
    {
        var path = AssetFileSystem.Normalize(reference);
        if (path.StartsWith("materials/", StringComparison.OrdinalIgnoreCase)) path = path["materials/".Length..];
        if (path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
        return $"materials/{path}.vtf";
    }

    /// <summary>Parses a material. <paramref name="include"/> returns the text of a patched base material.</summary>
    public static Vmt Parse(string text, Func<string, string?>? include = null)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var includes = new List<string>();
        var shader = Load(text, include, parameters, includes, 0);
        return new Vmt(shader, parameters, includes);
    }

    private static string Load(string text, Func<string, string?>? include, Dictionary<string, string> parameters,
        List<string> includes, int depth)
    {
        if (depth > 8) throw new InvalidDataException("VMT patch chain is too deep.");
        var root = KeyValues.Parse(text).Children.FirstOrDefault(c => c.Value is null)
            ?? throw new InvalidDataException("VMT has no shader block.");

        if (!root.Is("patch"))
        {
            foreach (var child in root.Children)
                if (child.Value is not null) parameters[child.Name] = child.Value;
            // DirectX 9 fallback blocks override the defaults on current hardware.
            foreach (var block in root.Children.Where(c => c.Value is null && c.Name.Contains("dx9", StringComparison.OrdinalIgnoreCase)
                         && !c.Name.StartsWith('<') && !c.Name.StartsWith('!')))
                foreach (var child in block.Children)
                    if (child.Value is not null) parameters[child.Name] = child.Value;
            return root.Name;
        }

        var path = root.Get("include") ?? throw new InvalidDataException("Patch material has no include.");
        path = AssetFileSystem.Normalize(path);
        includes.Add(path);
        var baseText = include?.Invoke(path) ?? throw new FileNotFoundException($"Included material not found: {path}");
        var shader = Load(baseText, include, parameters, includes, depth + 1);
        foreach (var operation in root.Children.Where(c => c.Is("insert") || c.Is("replace")))
            foreach (var child in operation.Children)
                if (child.Value is not null) parameters[child.Name] = child.Value;
        return shader;
    }
}
