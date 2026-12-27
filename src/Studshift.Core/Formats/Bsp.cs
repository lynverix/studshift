using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>Source BSP v19–21: entities, brushes, brush entity models and the pakfile.</summary>
public sealed partial class Bsp
{
    private const int LumpEntities = 0, LumpPlanes = 1, LumpTexData = 2, LumpNodes = 5, LumpTexInfo = 6,
        LumpLeafs = 10, LumpModels = 14, LumpLeafBrushes = 17, LumpBrushes = 18, LumpBrushSides = 19,
        LumpDispInfo = 26, LumpGameLump = 35, LumpPakfile = 40, LumpStringData = 43, LumpStringTable = 44;

    private readonly byte[] _data;
    private readonly (int Offset, int Length, int Version)[] _lumps = new (int, int, int)[64];
    private readonly Dictionary<int, byte[]> _decompressed = [];

    public int Version { get; }
    /// <summary>CS:GO maps are version 21 with the same layout as CS:S maps, but use that game's files.</summary>
    public bool IsGlobalOffensive => Version == 21;
    public int DisplacementCount => Lump(LumpDispInfo).Length / 176;
    public byte[] Pakfile => Lump(LumpPakfile).ToArray();

    private Bsp(byte[] data)
    {
        _data = data;
        if (data.Length < 1036 || !data.AsSpan(0, 4).SequenceEqual("VBSP"u8))
            throw new InvalidDataException("Not a Source BSP file.");
        Version = Int(data, 4);
        if (Version is < 19 or > 21) throw new InvalidDataException($"Unsupported BSP version {Version}.");
        for (var i = 0; i < 64; i++)
        {
            var at = 8 + i * 16;
            var (offset, length, version) = (Int(data, at), Int(data, at + 4), Int(data, at + 8));
            if (offset < 0 || length < 0 || (long)offset + length > data.Length)
                throw new InvalidDataException($"BSP lump {i} is out of bounds.");
            _lumps[i] = (offset, length, version);
        }
    }

    public static Bsp Parse(byte[] data) => new(data);

    private ReadOnlySpan<byte> Lump(int index)
    {
        var (offset, length, _) = _lumps[index];
        var span = _data.AsSpan(offset, length);
        // The pakfile and game lump compress their own entries instead.
        if (index is LumpPakfile or LumpGameLump || !span.StartsWith("LZMA"u8)) return span;
        if (!_decompressed.TryGetValue(index, out var data)) _decompressed[index] = data = Lzma.DecompressValve(span);
        return data;
    }

    private static int Int(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]);
    private static ushort UShort(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
    private static float Float(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadSingleLittleEndian(s[at..]);

    public List<MapEntity> Entities()
    {
        var text = Encoding.UTF8.GetString(Lump(LumpEntities)).TrimEnd('\0');
        // The lump is a sequence of anonymous blocks; give each a key so it parses as KeyValues.
        var entities = new List<MapEntity>();
        var start = -1;
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (c == '{') start = i;
            else if (c == '}' && start >= 0)
            {
                var block = KeyValues.Parse("e " + text[start..(i + 1)]).Children[0];
                entities.Add(new MapEntity([.. block.Children.Where(p => p.Value != null)
                    .Select(p => KeyValuePair.Create(p.Name, p.Value!))]));
                start = -1;
            }
        }
        return entities;
    }

    public MapModel ToMapModel(string name)
    {
        var map = new MapModel { Name = name };
        map.Entities.AddRange(Entities());

        var planes = Lump(LumpPlanes);
        var sides = Lump(LumpBrushSides);
        var brushes = Lump(LumpBrushes);
        var materials = MaterialNames();
        var count = brushes.Length / 12;
        var owners = BrushOwners(count, map);

        for (var i = 0; i < count; i++)
        {
            var (first, sideCount, contents) = (Int(brushes, i * 12), Int(brushes, i * 12 + 4), Int(brushes, i * 12 + 8));
            var (entity, origin, angles) = owners.GetValueOrDefault(i);
            var list = new List<MapSide>(sideCount);
            for (var s = first; s < first + sideCount; s++)
            {
                if (sides[s * 8 + 6] != 0) continue; // bevel planes exist only for box traces
                var p = UShort(sides, s * 8) * 20;
                var normal = new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8));
                double distance = Float(planes, p + 12);
                if (entity is not null)
                {
                    normal = PropCollision.Rotate(normal, angles);
                    distance += normal.Dot(origin);
                }
                var texinfo = BinaryPrimitives.ReadInt16LittleEndian(sides[(s * 8 + 2)..]);
                list.Add(new MapSide(new Plane(normal, distance), materials(texinfo)));
            }
            map.Brushes.Add(new MapBrush(i, list, contents, entity));
        }

        if (DisplacementCount > 0)
            map.Terrain.AddRange(Faces(out _).Where(f => f.Normals != null && f.Solid).Select(f => new Polygon(f.Normal, f.Vertices)));
        if (Lump(LumpGameLump).Length > 4)
            map.Warnings.Add("Static props (game lump) are not exported yet.");
        return map;
    }

    private Func<int, string> MaterialNames()
    {
        var texinfo = Lump(LumpTexInfo).ToArray();
        var texdata = Lump(LumpTexData).ToArray();
        var table = Lump(LumpStringTable).ToArray();
        var strings = Lump(LumpStringData).ToArray();
        return index =>
        {
            if (index < 0 || index >= texinfo.Length / 72) return "";
            var data = Int(texinfo, index * 72 + 68);
            if (data < 0 || data >= texdata.Length / 32) return "";
            var start = Int(table, Int(texdata, data * 32 + 12) * 4);
            var end = Array.IndexOf(strings, (byte)0, start);
            var name = Encoding.UTF8.GetString(strings, start, (end < 0 ? strings.Length : end) - start);
            return name.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        };
    }

    // Brush entities reference a submodel whose BSP subtree lists its brushes.
    private Dictionary<int, (MapEntity?, Vec3, Vec3)> BrushOwners(int brushCount, MapModel map)
    {
        var owners = new Dictionary<int, (MapEntity?, Vec3, Vec3)>();
        var models = Lump(LumpModels);
        var nodes = Lump(LumpNodes);
        var leafs = Lump(LumpLeafs);
        var leafBrushes = Lump(LumpLeafBrushes);
        var leafSize = _lumps[LumpLeafs].Version == 0 ? 56 : 32;

        foreach (var entity in map.Entities)
        {
            if (entity.Get("model") is not ['*', .. var number] || !int.TryParse(number, out var model)
                || model <= 0 || model >= models.Length / 48) continue;
            var owner = (entity, ParseVector(entity.Get("origin")), ParseVector(entity.Get("angles")));

            var pending = new Stack<int>([Int(models, model * 48 + 36)]);
            var visited = 0;
            while (pending.TryPop(out var node))
            {
                if (++visited > nodes.Length / 32 + leafs.Length / leafSize + 1)
                    throw new InvalidDataException("BSP model tree contains a cycle.");
                if (node >= 0)
                {
                    pending.Push(Int(nodes, node * 32 + 4));
                    pending.Push(Int(nodes, node * 32 + 8));
                    continue;
                }
                var leaf = (-1 - node) * leafSize;
                var (first, n) = (UShort(leafs, leaf + 24), UShort(leafs, leaf + 26));
                for (var i = first; i < first + n; i++)
                {
                    var brush = UShort(leafBrushes, i * 2);
                    if (brush < brushCount) owners[brush] = owner;
                }
            }
        }
        return owners;
    }

    private static Vec3 ParseVector(string? text)
    {
        var parts = text?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts is not { Length: 3 }) return default;
        var v = parts.Select(p => double.TryParse(p, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
        return new Vec3(v[0], v[1], v[2]);
    }
}
