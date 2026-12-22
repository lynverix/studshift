using System.Buffers.Binary;
using System.IO.Compression;

namespace Studshift.Tests;

public static class Images
{
    /// <summary>32-bit uncompressed TGA with every channel varying independently.</summary>
    public static byte[] GradientTga(int width, int height)
    {
        var tga = new byte[18 + width * height * 4];
        tga[2] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(14), (ushort)height);
        tga[16] = 32;
        tga[17] = 0x28; // top-left origin, 8 alpha bits
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var at = 18 + (y * width + x) * 4;
                tga[at] = (byte)(x * 7 + 20);             // blue
                tga[at + 1] = (byte)(y * 9 + 50);         // green
                tga[at + 2] = (byte)(255 - x * 5);        // red
                tga[at + 3] = (byte)((x + y) * 4 + 3);    // alpha
            }
        return tga;
    }

    /// <summary>Decodes 8-bit RGB, RGBA, gray, gray-alpha or palette PNG to RGBA.</summary>
    public static (int Width, int Height, byte[] Rgba) ReadPng(byte[] png)
    {
        int width = 0, height = 0, type = 0;
        byte[] palette = [], transparency = [];
        var idat = new MemoryStream();
        for (var at = 8; at < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            var name = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            var data = png.AsSpan(at + 8, length);
            if (name == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                Assert.Equal(8, data[8]);
                Assert.Equal(0, data[12]);
                type = data[9];
            }
            else if (name == "PLTE") palette = data.ToArray();
            else if (name == "tRNS") transparency = data.ToArray();
            else if (name == "IDAT") idat.Write(data);
            at += length + 12;
        }

        var channels = type switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new InvalidDataException($"PNG type {type}") };
        var stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        idat.Position = 0;
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress)) zlib.ReadExactly(raw);

        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
            for (var i = 0; i < stride; i++)
            {
                var o = y * stride + i;
                int a = i >= channels ? pixels[o - channels] : 0;
                int b = y > 0 ? pixels[o - stride] : 0;
                int c = i >= channels && y > 0 ? pixels[o - stride - channels] : 0;
                var predicted = raw[y * (stride + 1)] switch
                {
                    0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    var f => throw new InvalidDataException($"PNG filter {f}"),
                };
                pixels[o] = (byte)(raw[y * (stride + 1) + 1 + i] + predicted);
            }

        var rgba = new byte[width * height * 4];
        for (var p = 0; p < width * height; p++)
        {
            var s = pixels.AsSpan(p * channels, channels);
            var color = type switch
            {
                0 => new byte[] { s[0], s[0], s[0], 255 },
                2 => [s[0], s[1], s[2], 255],
                3 => [palette[s[0] * 3], palette[s[0] * 3 + 1], palette[s[0] * 3 + 2], s[0] < transparency.Length ? transparency[s[0]] : (byte)255],
                4 => [s[0], s[0], s[0], s[1]],
                _ => [s[0], s[1], s[2], s[3]],
            };
            color.CopyTo(rgba, p * 4);
        }
        return (width, height, rgba);
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
