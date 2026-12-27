using System.Buffers.Binary;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

public readonly record struct MdlVertex(Vec3 Position, Vec3 Normal, double U, double V);

/// <summary>Triangles using one material slot. Indices are clockwise seen from the front, as stored.</summary>
public sealed record MdlMesh(int Material, List<int> Indices)
{
    /// <summary>For each index, its place in the mesh's hardware vertex list, which prop lighting is stored by.</summary>
    public List<int> Hardware { get; init; } = [];
    public int HardwareCount { get; init; }
}

/// <summary>
/// The most detailed level of a studio model in its reference pose: .mdl (structure and materials),
/// .vvd (vertices) and .vtx (triangles). Only the first choice of each body group is read.
/// </summary>
public sealed record Mdl(
    IReadOnlyList<MdlVertex> Vertices, IReadOnlyList<MdlMesh> Meshes,
    IReadOnlyList<string> Textures, IReadOnlyList<string> Directories, IReadOnlyList<int[]> Skins)
{
    /// <summary>The point the game measures the light at, around the model's origin.</summary>
    public Vec3 LitFrom { get; init; }

    private const int VertexSize = 48;

    /// <summary>Material names to try, in order, for a mesh drawn with the given skin.</summary>
    public IEnumerable<string> Materials(int slot, int skin)
    {
        if (Skins.Count > 0)
        {
            var family = Skins[skin >= 0 && skin < Skins.Count ? skin : 0];
            if (slot >= 0 && slot < family.Length) slot = family[slot];
        }
        if (slot < 0 || slot >= Textures.Count) return [];
        var name = Textures[slot];
        return Directories.Append("").Select(d => (d + name).Replace('\\', '/').TrimStart('/'));
    }

    public static Mdl Parse(byte[] mdl, byte[] vvd, byte[] vtx)
    {
        try
        {
            return Read(mdl, vvd, vtx);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("Corrupt model: an offset is out of bounds.", e);
        }
    }

    private static Mdl Read(byte[] mdl, byte[] vvd, byte[] vtx)
    {
        if (mdl.Length < 240 || !mdl.AsSpan(0, 4).SequenceEqual("IDST"u8)) throw new InvalidDataException("Not a studio model.");
        var version = Int(mdl, 4);
        if (version is < 44 or > 49) throw new InvalidDataException($"Unsupported model version {version}.");
        if (vvd.Length < 64 || !vvd.AsSpan(0, 4).SequenceEqual("IDSV"u8) || Int(vvd, 8) != Int(mdl, 8))
            throw new InvalidDataException("The .vvd file does not belong to this model.");
        if (vtx.Length < 36 || Int(vtx, 0) != 7 || Int(vtx, 16) != Int(mdl, 8))
            throw new InvalidDataException("The .vtx file does not belong to this model.");

        var textures = Enumerable.Range(0, Int(mdl, 204)).Select(i => Int(mdl, 208) + i * 64)
            .Select(at => Text(mdl, at + Int(mdl, at))).ToList();
        var directories = Enumerable.Range(0, Int(mdl, 212)).Select(i => Text(mdl, Int(mdl, Int(mdl, 216) + i * 4))).ToList();
        var (references, families, table) = (Int(mdl, 220), Int(mdl, 224), Int(mdl, 228));
        var skins = Enumerable.Range(0, families).Select(f =>
            Enumerable.Range(0, references).Select(r => (int)Short(mdl, table + (f * references + r) * 2)).ToArray()).ToList();

        var vertices = Vertexes(vvd);
        var meshes = new List<MdlMesh>();
        var parts = Int(mdl, 232);
        if (Int(vtx, 28) != parts) throw new InvalidDataException("The .vtx file has different body parts.");
        for (var p = 0; p < parts; p++)
        {
            var part = Int(mdl, 236) + p * 16;
            if (Int(mdl, part + 4) < 1) continue;
            var model = part + Int(mdl, part + 12);
            var stripPart = Int(vtx, 32) + p * 8;
            var stripModel = stripPart + Int(vtx, stripPart + 4);
            var lod = stripModel + Int(vtx, stripModel + 4);
            var firstVertex = Int(mdl, model + 84) / VertexSize;

            for (var m = 0; m < Int(mdl, model + 72); m++)
            {
                var mesh = model + Int(mdl, model + 76) + m * 116;
                var meshVertex = firstVertex + Int(mdl, mesh + 12);
                var stripMesh = lod + Int(vtx, lod + 4) + m * 9;
                var indices = new List<int>();
                var hardware = new List<int>();
                var before = 0;
                for (var g = 0; g < Int(vtx, stripMesh); g++)
                {
                    var group = stripMesh + Int(vtx, stripMesh + 4) + g * 25;
                    var (vertexAt, indexAt) = (group + Int(vtx, group + 4), group + Int(vtx, group + 12));
                    for (var i = 0; i < Int(vtx, group + 8); i++)
                    {
                        var local = (ushort)Short(vtx, indexAt + i * 2);
                        if (local >= Int(vtx, group)) throw new InvalidDataException("Triangle index out of range.");
                        var index = meshVertex + (ushort)Short(vtx, vertexAt + local * 9 + 4);
                        if (index >= vertices.Count) throw new InvalidDataException("Vertex index out of range.");
                        indices.Add(index);
                        hardware.Add(before + local);
                    }
                    before += Int(vtx, group);
                }
                if (indices.Count % 3 != 0) throw new InvalidDataException("Triangle strips are not supported.");
                meshes.Add(new MdlMesh(Int(mdl, mesh), indices) { Hardware = hardware, HardwareCount = before });
            }
        }
        return new Mdl(vertices, meshes, textures, directories, skins) { LitFrom = Vector(mdl, 92) };
    }

    // Vertices shared between detail levels are stored once; the fixup table puts them in order.
    private static List<MdlVertex> Vertexes(byte[] vvd)
    {
        var (count, fixups, table, data) = (Int(vvd, 16), Int(vvd, 48), Int(vvd, 52), Int(vvd, 56));
        var ranges = fixups == 0
            ? [(0, count)]
            : Enumerable.Range(0, fixups).Select(i => (Int(vvd, table + i * 12 + 4), Int(vvd, table + i * 12 + 8))).ToList();
        var result = new List<MdlVertex>();
        foreach (var (first, length) in ranges)
            for (var i = first; i < first + length; i++)
            {
                var at = data + i * VertexSize;
                result.Add(new MdlVertex(Vector(vvd, at + 16), Vector(vvd, at + 28), Float(vvd, at + 40), Float(vvd, at + 44)));
            }
        return result;
    }

    private static int Int(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
    private static short Short(byte[] data, int at) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(at));
    private static float Float(byte[] data, int at) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at));
    private static Vec3 Vector(byte[] data, int at) => new(Float(data, at), Float(data, at + 4), Float(data, at + 8));

    private static string Text(byte[] data, int at)
    {
        var end = Array.IndexOf(data, (byte)0, at);
        return Encoding.UTF8.GetString(data, at, (end < 0 ? data.Length : end) - at);
    }
}
