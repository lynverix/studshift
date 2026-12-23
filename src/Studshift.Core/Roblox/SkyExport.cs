using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Imaging;

namespace Studshift.Core.Roblox;

/// <summary>
/// The map's six sky pictures, laid out for a Roblox Sky. The side mapping was derived by matching
/// the seams of Roblox's own default sky.
/// </summary>
public static class SkyExport
{
    // Source suffix, Roblox Sky property, and whether the picture is turned half way round.
    private static readonly (string Suffix, string Property, bool Turned)[] Faces =
    [
        ("rt", "SkyboxLf", false), ("lf", "SkyboxRt", false), ("bk", "SkyboxFt", false),
        ("ft", "SkyboxBk", false), ("up", "SkyboxUp", true), ("dn", "SkyboxDn", true),
    ];

    /// <param name="save">Writes one picture: file, source path, width, height and RGBA.</param>
    /// <returns>Sky property to picture file.</returns>
    public static Dictionary<string, string> Export(
        string sky, AssetFileSystem assets, Action<string, string, int, int, byte[]> save, ICollection<string> missing)
    {
        var result = new Dictionary<string, string>();
        foreach (var (suffix, property, turned) in Faces)
        {
            var material = $"materials/skybox/{sky}{suffix}.vmt";
            try
            {
                var asset = assets.TryRead(material) ?? throw new FileNotFoundException();
                var vmt = Vmt.Parse(System.Text.Encoding.UTF8.GetString(asset.Data),
                    p => assets.TryRead(p) is { } a ? System.Text.Encoding.UTF8.GetString(a.Data) : null);
                var reference = vmt.Get("$basetexture") ?? vmt.Get("$hdrbasetexture")
                    ?? throw new InvalidDataException("no ordinary $basetexture (HDR only)");
                var path = Vmt.TexturePath(reference);
                var vtf = Vtf.Parse((assets.TryRead(path) ?? throw new FileNotFoundException()).Data);
                var mip = 0;
                while (mip < vtf.MipCount - 1 && Math.Max(vtf.Width, vtf.Height) >> mip > 1024) mip++;
                int width = Math.Max(1, vtf.Width >> mip), height = Math.Max(1, vtf.Height >> mip);
                var (size, rgba) = Square(vtf.DecodeRgba(mip: mip), width, height, turned);
                var file = $"textures/sky/{property}.png";
                save(file, path, size, size, rgba);
                result[property] = file;
            }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
            {
                missing.Add($"{material}: {(e is FileNotFoundException ? "not found" : e.Message)}");
            }
        }
        return result;
    }

    /// <summary>
    /// Opaque and square. Source sides are often half height, with the bottom edge carried on downwards.
    /// </summary>
    public static (int Size, byte[] Rgba) Square(byte[] rgba, int width, int height, bool turned)
    {
        var size = Math.Max(width, height);
        var result = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var from = (Math.Min(y, height - 1) * width + Math.Min(x, width - 1)) * 4;
                var to = turned ? (size * size - 1 - (y * size + x)) * 4 : (y * size + x) * 4;
                rgba.AsSpan(from, 3).CopyTo(result.AsSpan(to));
                result[to + 3] = 255;
            }
        return (size, result);
    }
}
