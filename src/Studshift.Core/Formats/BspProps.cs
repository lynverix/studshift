using System.Globalization;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>A model placed in the map. Origin is in Source units; angles are pitch, yaw, roll.</summary>
public sealed record BspProp(string Model, Vec3 Origin, Vec3 Angles, int Skin, int Lighting = -1)
{
    /// <summary>Where the mapper wants the model lit from, when not from its own centre.</summary>
    public Vec3? LitFrom { get; init; }
}

public sealed partial class Bsp
{
    private const int StaticProps = 0x73707270; // "sprp"

    /// <summary>Static props from the game lump, then drawn prop entities.</summary>
    public List<BspProp> Props()
    {
        var props = new List<BspProp>();
        var lump = Lump(LumpGameLump);
        var count = lump.Length >= 4 ? Int(lump, 0) : 0;
        for (var i = 0; i < count; i++)
        {
            var entry = 4 + i * 16;
            if (Int(lump, entry) != StaticProps) continue;
            // Offsets count from the start of the file. A compressed entry states its own packed size.
            var (flags, offset, length) = (UShort(lump, entry + 4), Int(lump, entry + 8), Int(lump, entry + 12));
            if (offset < 0 || offset >= _data.Length || length < 0) throw new InvalidDataException("The static prop lump is out of bounds.");
            ReadStaticProps((flags & 1) != 0 ? Lzma.DecompressValve(_data.AsSpan(offset)) : _data.AsSpan(offset, length), props);
        }

        foreach (var entity in Entities())
            if (entity.ClassName.StartsWith("prop_", StringComparison.OrdinalIgnoreCase) && entity.Get("rendermode") != "10"
                && entity.Get("model") is { } model && model.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase))
                props.Add(new BspProp(model, ParseVector(entity.Get("origin")), ParseVector(entity.Get("angles")),
                    int.TryParse(entity.Get("skin"), CultureInfo.InvariantCulture, out var skin) ? skin : 0));
        return props;
    }

    // Model names, a leaf list, then fixed-size records whose size depends on the version.
    private static void ReadStaticProps(ReadOnlySpan<byte> data, List<BspProp> props)
    {
        var names = new string[Int(data, 0)];
        for (var i = 0; i < names.Length; i++)
        {
            var name = data.Slice(4 + i * 128, 128);
            var end = name.IndexOf((byte)0);
            names[i] = Encoding.UTF8.GetString(end < 0 ? name : name[..end]);
        }
        var at = 4 + names.Length * 128;
        at += 4 + Int(data, at) * 2;
        var count = Int(data, at);
        at += 4;
        if (count == 0) return;
        var size = (data.Length - at) / count;
        if (count < 0 || size < 36) throw new InvalidDataException("Unrecognised static prop records.");
        for (var i = 0; i < count; i++)
        {
            var record = data.Slice(at + i * size, size);
            var model = UShort(record, 24);
            if (model >= names.Length) throw new InvalidDataException("A static prop names a model that is not listed.");
            // Newer maps, with 72 bytes for each prop, keep the flags near the end.
            props.Add(new BspProp(names[model],
                new Vec3(Float(record, 0), Float(record, 4), Float(record, 8)),
                new Vec3(Float(record, 12), Float(record, 16), Float(record, 20)), Int(record, 32), i)
            {
                LitFrom = size >= 56 && ((size == 72 ? Int(record, 64) : record[31]) & 2) != 0 ? new Vec3(Float(record, 44), Float(record, 48), Float(record, 52)) : null,
            });
        }
    }
}
