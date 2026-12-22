using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Studshift.Core.Formats;

public sealed record PakEntry(string Path, int Method, uint Crc, int CompressedSize, int Size, int HeaderOffset);

/// <summary>Zip reader for BSP pakfiles, which may use LZMA (method 14) that ZipArchive rejects.</summary>
public sealed class PakZip
{
    private readonly byte[] _data;
    public List<PakEntry> Entries { get; } = [];

    public PakZip(byte[] data)
    {
        _data = data;
        var end = data.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (end < 0 || end + 22 > data.Length) throw new InvalidDataException("Pakfile has no zip directory.");
        int count = U16(end + 10), at = I32(end + 16);
        for (var i = 0; i < count; i++)
        {
            if (at < 0 || at + 46 > data.Length || !data.AsSpan(at, 4).SequenceEqual("PK\u0001\u0002"u8))
                throw new InvalidDataException("Corrupt pakfile directory.");
            int nameLength = U16(at + 28), extra = U16(at + 30), comment = U16(at + 32);
            Entries.Add(new PakEntry(Encoding.UTF8.GetString(data, at + 46, nameLength), U16(at + 10),
                (uint)I32(at + 16), I32(at + 20), I32(at + 24), I32(at + 42)));
            at += 46 + nameLength + extra + comment;
        }
    }

    public byte[] Read(PakEntry entry)
    {
        var header = entry.HeaderOffset;
        var start = header + 30 + U16(header + 26) + U16(header + 28);
        var packed = _data.AsSpan(start, entry.CompressedSize);
        var result = entry.Method switch
        {
            0 => packed.ToArray(),
            8 => Inflate(packed.ToArray(), entry.Size),
            // 2 bytes version, 2 bytes property size, properties, stream.
            14 => Lzma.Decompress(packed.Slice(4, 5), packed[(4 + BinaryPrimitives.ReadUInt16LittleEndian(packed[2..]))..], entry.Size),
            var method => throw new InvalidDataException($"Unsupported pakfile compression {method}: {entry.Path}"),
        };
        return Crc32.Compute(result) == entry.Crc ? result : throw new InvalidDataException($"CRC mismatch in pakfile: {entry.Path}");
    }

    private static byte[] Inflate(byte[] packed, int size)
    {
        var result = new byte[size];
        using var stream = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        stream.ReadExactly(result);
        return result;
    }

    private ushort U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at));
    private int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(at));
}
