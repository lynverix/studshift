using System.Buffers.Binary;

namespace Studshift.Core.Formats;

/// <summary>BC1/BC2/BC3 block decompression to RGBA8.</summary>
internal static class Dxt
{
    public static void Decode(VtfFormat format, int width, int height, ReadOnlySpan<byte> source, byte[] output)
    {
        var dxt1 = format is VtfFormat.DXT1 or VtfFormat.DXT1OneBitAlpha;
        var blockSize = dxt1 ? 8 : 16;
        Span<byte> colors = stackalloc byte[16];
        Span<byte> alphas = stackalloc byte[16];
        var offset = 0;

        for (var by = 0; by < height; by += 4)
            for (var bx = 0; bx < width; bx += 4, offset += blockSize)
            {
                var block = source.Slice(offset, blockSize);
                var color = block[^8..];
                var c0 = BinaryPrimitives.ReadUInt16LittleEndian(color);
                var c1 = BinaryPrimitives.ReadUInt16LittleEndian(color[2..]);
                Expand(c0, colors);
                Expand(c1, colors[4..]);
                var fourColor = !dxt1 || c0 > c1;
                for (var i = 0; i < 3; i++)
                {
                    colors[8 + i] = (byte)(fourColor ? (2 * colors[i] + colors[4 + i]) / 3 : (colors[i] + colors[4 + i]) / 2);
                    colors[12 + i] = (byte)(fourColor ? (colors[i] + 2 * colors[4 + i]) / 3 : 0);
                }
                colors[11] = 255;
                colors[15] = (byte)(fourColor ? 255 : 0);

                if (format == VtfFormat.DXT3)
                    for (var i = 0; i < 16; i++)
                        alphas[i] = (byte)(((block[i / 2] >> (i % 2 * 4)) & 0xF) * 17);
                else if (format == VtfFormat.DXT5)
                    DecodeAlpha(block, alphas);

                var indices = BinaryPrimitives.ReadUInt32LittleEndian(color[4..]);
                for (var i = 0; i < 16; i++)
                {
                    int x = bx + i % 4, y = by + i / 4;
                    if (x >= width || y >= height) continue;
                    var at = (y * width + x) * 4;
                    colors.Slice((int)((indices >> (i * 2)) & 3) * 4, 4).CopyTo(output.AsSpan(at));
                    if (!dxt1) output[at + 3] = alphas[i];
                }
            }
    }

    private static void Expand(ushort c, Span<byte> rgba)
    {
        int r = c >> 11, g = (c >> 5) & 0x3F, b = c & 0x1F;
        rgba[0] = (byte)((r << 3) | (r >> 2));
        rgba[1] = (byte)((g << 2) | (g >> 4));
        rgba[2] = (byte)((b << 3) | (b >> 2));
        rgba[3] = 255;
    }

    private static void DecodeAlpha(ReadOnlySpan<byte> block, Span<byte> alphas)
    {
        int a0 = block[0], a1 = block[1];
        var bits = BinaryPrimitives.ReadUInt64LittleEndian(block) >> 16;
        for (var i = 0; i < 16; i++, bits >>= 3)
        {
            var index = (int)(bits & 7);
            alphas[i] = (byte)(index switch
            {
                0 => a0,
                1 => a1,
                _ when a0 > a1 => ((8 - index) * a0 + (index - 1) * a1) / 7,
                6 => 0,
                7 => 255,
                _ => ((6 - index) * a0 + (index - 1) * a1) / 5,
            });
        }
    }
}
