using System.Text;

namespace Studshift.Core.Formats;

public sealed record VpkEntry(string Path, uint Crc, byte[] Preload, ushort Archive, uint Offset, uint Length);

/// <summary>VPK v1/v2 directory reader. Only the tree is kept in memory.</summary>
public sealed class Vpk
{
    private const ushort EmbeddedArchive = 0x7FFF;
    private long _dataStart;

    public string DirectoryFile { get; }
    public Dictionary<string, VpkEntry> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

    private Vpk(string file) => DirectoryFile = file;

    public static Vpk Open(string file)
    {
        var vpk = new Vpk(file);
        using var reader = new BinaryReader(File.OpenRead(file));
        if (reader.ReadUInt32() != 0x55AA1234) throw new InvalidDataException($"Not a VPK directory: {file}");
        var version = reader.ReadUInt32();
        if (version is not (1 or 2)) throw new InvalidDataException($"Unsupported VPK version {version}: {file}");
        var treeSize = reader.ReadUInt32();
        if (version == 2) reader.ReadBytes(16);
        vpk._dataStart = reader.BaseStream.Position + treeSize;

        for (var ext = ReadString(reader); ext.Length > 0; ext = ReadString(reader))
            for (var dir = ReadString(reader); dir.Length > 0; dir = ReadString(reader))
                for (var name = ReadString(reader); name.Length > 0; name = ReadString(reader))
                {
                    var crc = reader.ReadUInt32();
                    var preload = reader.ReadUInt16();
                    var archive = reader.ReadUInt16();
                    var offset = reader.ReadUInt32();
                    var length = reader.ReadUInt32();
                    if (reader.ReadUInt16() != 0xFFFF) throw new InvalidDataException($"Corrupt VPK entry in {file}");
                    var path = (dir == " " ? "" : dir + "/") + name + (ext == " " ? "" : "." + ext);
                    vpk.Entries[path] = new VpkEntry(path, crc, reader.ReadBytes(preload), archive, offset, length);
                }
        return vpk;
    }

    public byte[] Read(VpkEntry entry)
    {
        var data = new byte[entry.Preload.Length + entry.Length];
        entry.Preload.CopyTo(data, 0);
        if (entry.Length > 0)
        {
            var embedded = entry.Archive == EmbeddedArchive;
            var file = embedded ? DirectoryFile : ArchivePath(entry.Archive);
            using var stream = File.OpenRead(file);
            stream.Position = entry.Offset + (embedded ? _dataStart : 0);
            stream.ReadExactly(data.AsSpan(entry.Preload.Length));
        }
        if (Crc32.Compute(data) != entry.Crc) throw new InvalidDataException($"CRC mismatch for {entry.Path} in {DirectoryFile}");
        return data;
    }

    private string ArchivePath(ushort index)
    {
        const string suffix = "_dir.vpk";
        if (!DirectoryFile.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{DirectoryFile} references numbered archives but is not a _dir.vpk");
        return $"{DirectoryFile[..^suffix.Length]}_{index:D3}.vpk";
    }

    private static string ReadString(BinaryReader reader)
    {
        var bytes = new List<byte>();
        for (var b = reader.ReadByte(); b != 0; b = reader.ReadByte()) bytes.Add(b);
        return Encoding.UTF8.GetString([.. bytes]);
    }
}
