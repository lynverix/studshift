using System.Buffers.Binary;
using System.IO.Compression;
using Studshift.Core.Formats;

namespace Studshift.Core.Imaging;

/// <summary>Minimal 8-bit PNG writer and reader. Opaque images are written as RGB.</summary>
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

    /// <summary>Reads 8-bit, non-interlaced PNGs into RGBA.</summary>
    public static (int Width, int Height, byte[] Rgba) Decode(ReadOnlySpan<byte> png)
    {
        if (png.Length < 33 || !png[..8].SequenceEqual(Signature)) throw new InvalidDataException("not a PNG");
        int width = 0, height = 0, type = 0;
        byte[] palette = [], alpha = [];
        var idat = new MemoryStream();
        for (var at = 8; at + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png[at..]);
            if (length < 0 || length > png.Length - at - 12) throw new InvalidDataException("damaged PNG");
            var name = png.Slice(at + 4, 4);
            var data = png.Slice(at + 8, length);
            if (name.SequenceEqual("IHDR"u8))
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                type = data[9];
                if (data[8] != 8 || data[12] != 0 || type is not (0 or 2 or 3 or 4 or 6))
                    throw new InvalidDataException("unsupported kind of PNG");
            }
            else if (name.SequenceEqual("PLTE"u8)) palette = data.ToArray();
            else if (name.SequenceEqual("tRNS"u8)) alpha = data.ToArray();
            else if (name.SequenceEqual("IDAT"u8)) idat.Write(data);
            at += length + 12;
        }
        if (width is <= 0 or > 8192 || height is <= 0 or > 8192) throw new InvalidDataException("unsupported image size");

        var channels = type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        var stride = width * channels;
        var rgba = new byte[width * height * 4];
        var previous = new byte[stride];
        var row = new byte[stride];
        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        for (var y = 0; y < height; y++)
        {
            var filter = zlib.ReadByte();
            zlib.ReadExactly(row);
            for (var i = 0; i < stride; i++)
            {
                int left = i < channels ? 0 : row[i - channels], up = previous[i], corner = i < channels ? 0 : previous[i - channels];
                var guess = left + up - corner;
                int dl = Math.Abs(guess - left), du = Math.Abs(guess - up), dc = Math.Abs(guess - corner);
                row[i] += (byte)(filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => dl <= du && dl <= dc ? left : du <= dc ? up : corner,
                    _ => 0,
                });
            }
            for (var x = 0; x < width; x++)
            {
                var pixel = rgba.AsSpan((y * width + x) * 4, 4);
                var from = row.AsSpan(x * channels, channels);
                if (type == 3)
                {
                    var index = from[0];
                    if (index * 3 + 3 > palette.Length) throw new InvalidDataException("damaged PNG");
                    palette.AsSpan(index * 3, 3).CopyTo(pixel);
                    pixel[3] = index < alpha.Length ? alpha[index] : (byte)255;
                    continue;
                }
                if (channels >= 3) from.CopyTo(pixel);
                else pixel[..3].Fill(from[0]);
                if (channels != 4) pixel[3] = channels == 2 ? from[1] : (byte)255;
            }
            (previous, row) = (row, previous);
        }
        return (width, height, rgba);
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
