using System.Buffers.Binary;
using System.IO.Compression;
using Studshift.Core.Formats;

namespace Studshift.Core.Imaging;

/// <summary>Minimal 8-bit PNG writer. Opaque images are written as RGB.</summary>
public static class Png
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba, CompressionLevel level = CompressionLevel.Optimal)
    {
        if (width <= 0 || height <= 0 || rgba.Length != width * height * 4)
            throw new ArgumentException("Pixel buffer does not match the image size.");

        var opaque = true;
        for (var i = 3; i < rgba.Length && opaque; i += 4) opaque = rgba[i] == 255;
        var channels = opaque ? 3 : 4;

        var idat = new MemoryStream();
        using (var zlib = new ZLibStream(idat, level, leaveOpen: true))
        {
            var row = new byte[1 + width * channels];
            var previous = new byte[width * channels];
            var current = new byte[width * channels];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                    rgba.Slice((y * width + x) * 4, channels).CopyTo(current.AsSpan(x * channels));
                row[0] = 2; // "Up" filter
                for (var i = 0; i < current.Length; i++) row[i + 1] = (byte)(current[i] - previous[i]);
                zlib.Write(row);
                (previous, current) = (current, previous);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = (byte)(opaque ? 2 : 6);

        var png = new MemoryStream();
        png.Write(Signature);
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, idat.ToArray());
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32.Compute(data, Crc32.Compute(type)));
        stream.Write(number);
    }
}
