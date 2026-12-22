using System.Buffers.Binary;

namespace Studshift.Core.Formats;

public enum VtfFormat
{
    None = -1,
    RGBA8888, ABGR8888, RGB888, BGR888, RGB565, I8, IA88, P8, A8, RGB888Bluescreen, BGR888Bluescreen,
    ARGB8888, BGRA8888, DXT1, DXT3, DXT5, BGRX8888, BGR565, BGRX5551, BGRA4444, DXT1OneBitAlpha,
    BGRA5551, UV88, UVWQ8888, RGBA16161616F, RGBA16161616, UVLX8888,
}

[Flags]
public enum VtfFlags : uint
{
    PointSample = 0x1, Trilinear = 0x2, ClampS = 0x4, ClampT = 0x8, Anisotropic = 0x10, HintDxt5 = 0x20,
    Srgb = 0x40, Normal = 0x80, NoMip = 0x100, NoLod = 0x200, MinMip = 0x400, Procedural = 0x800,
    OneBitAlpha = 0x1000, EightBitAlpha = 0x2000, EnvironmentMap = 0x4000, RenderTarget = 0x8000,
    SsBump = 0x8000000,
}

/// <summary>VTF 7.0–7.5 reader. Decodes any mip/frame/face/slice to RGBA8.</summary>
public sealed class Vtf
{
    private readonly byte[] _data;
    private readonly long _imageOffset;

    public int Major { get; private init; }
    public int Minor { get; private init; }
    public int Width { get; private init; }
    public int Height { get; private init; }
    public int Depth { get; private init; }
    public VtfFlags Flags { get; private init; }
    public VtfFormat Format { get; private init; }
    public int Frames { get; private init; }
    public int FirstFrame { get; private init; }
    public int Faces { get; private init; }
    public int MipCount { get; private init; }
    public float BumpScale { get; private init; }
    public float[] Reflectivity { get; private init; } = [];
    public bool IsHdr => Format is VtfFormat.RGBA16161616F or VtfFormat.RGBA16161616;

    private Vtf(byte[] data, long imageOffset) => (_data, _imageOffset) = (data, imageOffset);

    public static Vtf Parse(byte[] data)
    {
        if (data.Length < 64 || !data.AsSpan(0, 4).SequenceEqual("VTF\0"u8))
            throw new InvalidDataException("Not a VTF file.");
        var reader = new BinaryReader(new MemoryStream(data));
        reader.ReadInt32();
        var major = reader.ReadInt32();
        var minor = reader.ReadInt32();
        if (major != 7 || minor is < 0 or > 5) throw new InvalidDataException($"Unsupported VTF version {major}.{minor}.");
        var headerSize = reader.ReadInt32();
        var width = reader.ReadUInt16();
        var height = reader.ReadUInt16();
        var flags = (VtfFlags)reader.ReadUInt32();
        var frames = reader.ReadUInt16();
        var firstFrame = reader.ReadUInt16();
        reader.ReadInt32();
        float[] reflectivity = [reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()];
        reader.ReadInt32();
        var bumpScale = reader.ReadSingle();
        var format = (VtfFormat)reader.ReadInt32();
        var mipCount = reader.ReadByte();
        var lowFormat = (VtfFormat)reader.ReadInt32();
        int lowWidth = reader.ReadByte(), lowHeight = reader.ReadByte();
        var depth = minor >= 2 ? Math.Max((int)reader.ReadUInt16(), 1) : 1;

        if (width == 0 || height == 0 || width > 16384 || height > 16384 || mipCount is 0 or > 15)
            throw new InvalidDataException($"Implausible VTF dimensions {width}x{height}, {mipCount} mips.");

        long imageOffset = -1;
        if (minor >= 3)
        {
            reader.ReadBytes(3);
            var resources = reader.ReadUInt32();
            reader.ReadBytes(8);
            if (resources > 32) throw new InvalidDataException("Too many VTF resources.");
            for (var i = 0; i < resources; i++)
            {
                var tag = reader.ReadUInt32();
                var offset = reader.ReadUInt32();
                if ((tag & 0xFFFFFF) == 0x30) imageOffset = offset;
            }
        }
        else
        {
            var lowSize = lowFormat == VtfFormat.None || lowWidth == 0 || lowHeight == 0 ? 0 : ImageSize(lowFormat, lowWidth, lowHeight);
            imageOffset = headerSize + lowSize;
        }
        if (imageOffset < 0) throw new InvalidDataException("VTF has no high resolution image.");

        var faces = 1;
        if (flags.HasFlag(VtfFlags.EnvironmentMap)) faces = firstFrame != 0xFFFF && minor < 5 ? 7 : 6;

        var vtf = new Vtf(data, imageOffset)
        {
            Major = major, Minor = minor, Width = width, Height = height, Depth = depth, Flags = flags,
            Format = format, Frames = Math.Max((int)frames, 1), FirstFrame = firstFrame, Faces = faces,
            MipCount = mipCount, BumpScale = bumpScale, Reflectivity = reflectivity,
        };
        var (end, length) = vtf.Locate(0, vtf.Frames - 1, faces - 1, depth - 1);
        if (end + length > data.Length) throw new InvalidDataException("VTF image data is truncated.");
        return vtf;
    }

    public static int ImageSize(VtfFormat format, int width, int height) => format switch
    {
        VtfFormat.DXT1 or VtfFormat.DXT1OneBitAlpha => checked((width + 3) / 4 * ((height + 3) / 4) * 8),
        VtfFormat.DXT3 or VtfFormat.DXT5 => checked((width + 3) / 4 * ((height + 3) / 4) * 16),
        _ => checked(width * height * BytesPerPixel(format)),
    };

    private static int BytesPerPixel(VtfFormat format) => format switch
    {
        VtfFormat.I8 or VtfFormat.A8 => 1,
        VtfFormat.IA88 or VtfFormat.UV88 or VtfFormat.RGB565 or VtfFormat.BGR565 or VtfFormat.BGRX5551
            or VtfFormat.BGRA4444 or VtfFormat.BGRA5551 => 2,
        VtfFormat.RGB888 or VtfFormat.BGR888 or VtfFormat.RGB888Bluescreen or VtfFormat.BGR888Bluescreen => 3,
        VtfFormat.RGBA8888 or VtfFormat.ABGR8888 or VtfFormat.ARGB8888 or VtfFormat.BGRA8888
            or VtfFormat.BGRX8888 or VtfFormat.UVWQ8888 or VtfFormat.UVLX8888 => 4,
        VtfFormat.RGBA16161616F or VtfFormat.RGBA16161616 => 8,
        _ => throw new InvalidDataException($"Unsupported VTF pixel format {(int)format}."),
    };

    public (int Width, int Height, int Depth) MipSize(int mip) =>
        (Math.Max(Width >> mip, 1), Math.Max(Height >> mip, 1), Math.Max(Depth >> mip, 1));

    private (long Offset, int Length) Locate(int mip, int frame, int face, int slice)
    {
        var offset = _imageOffset;
        for (var level = MipCount - 1; level > mip; level--)
        {
            var (w, h, d) = MipSize(level);
            offset += (long)ImageSize(Format, w, h) * d * Faces * Frames;
        }
        var size = MipSize(mip);
        var length = ImageSize(Format, size.Width, size.Height);
        return (offset + (long)length * ((long)(frame * Faces + face) * size.Depth + slice), length);
    }

    public byte[] DecodeRgba(int frame = 0, int face = 0, int slice = 0, int mip = 0)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)mip, (uint)MipCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)frame, (uint)Frames);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)face, (uint)Faces);
        var (w, h, d) = MipSize(mip);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)slice, (uint)d);
        var (offset, length) = Locate(mip, frame, face, slice);
        return Decode(Format, w, h, _data.AsSpan(checked((int)offset), length));
    }

    public static byte[] Decode(VtfFormat format, int width, int height, ReadOnlySpan<byte> source)
    {
        var output = new byte[checked(width * height * 4)];
        if (format is VtfFormat.DXT1 or VtfFormat.DXT1OneBitAlpha or VtfFormat.DXT3 or VtfFormat.DXT5)
        {
            Dxt.Decode(format, width, height, source, output);
            return output;
        }

        var bpp = BytesPerPixel(format);
        for (int i = 0, o = 0; o < output.Length; i += bpp, o += 4)
        {
            var p = source.Slice(i, bpp);
            var (r, g, b, a) = format switch
            {
                VtfFormat.RGBA8888 or VtfFormat.UVWQ8888 or VtfFormat.UVLX8888 => (p[0], p[1], p[2], p[3]),
                VtfFormat.ABGR8888 => (p[3], p[2], p[1], p[0]),
                // VTFLib's channel order (R=3, G=0, B=1, A=2), not what the name suggests.
                VtfFormat.ARGB8888 => (p[3], p[0], p[1], p[2]),
                VtfFormat.BGRA8888 => (p[2], p[1], p[0], p[3]),
                VtfFormat.BGRX8888 => (p[2], p[1], p[0], (byte)255),
                VtfFormat.RGB888 => (p[0], p[1], p[2], (byte)255),
                VtfFormat.BGR888 => (p[2], p[1], p[0], (byte)255),
                VtfFormat.RGB888Bluescreen => Bluescreen(p[0], p[1], p[2]),
                VtfFormat.BGR888Bluescreen => Bluescreen(p[2], p[1], p[0]),
                VtfFormat.I8 => (p[0], p[0], p[0], (byte)255),
                VtfFormat.IA88 => (p[0], p[0], p[0], p[1]),
                VtfFormat.A8 => ((byte)0, (byte)0, (byte)0, p[0]),
                VtfFormat.UV88 => (p[0], p[1], (byte)0, (byte)255),
                VtfFormat.RGB565 => Packed(p, 0, 5, 5, 6, 11, 5, 0, 0),
                VtfFormat.BGR565 => Packed(p, 11, 5, 5, 6, 0, 5, 0, 0),
                VtfFormat.BGRX5551 => Packed(p, 10, 5, 5, 5, 0, 5, 0, 0),
                VtfFormat.BGRA5551 => Packed(p, 10, 5, 5, 5, 0, 5, 15, 1),
                VtfFormat.BGRA4444 => Packed(p, 8, 4, 4, 4, 0, 4, 12, 4),
                VtfFormat.RGBA16161616 => (p[1], p[3], p[5], p[7]),
                VtfFormat.RGBA16161616F => (Half(p, 0), Half(p, 2), Half(p, 4), Half(p, 6)),
                _ => throw new InvalidDataException($"Unsupported VTF pixel format {format}."),
            };
            output[o] = r;
            output[o + 1] = g;
            output[o + 2] = b;
            output[o + 3] = a;
        }
        return output;
    }

    private static (byte, byte, byte, byte) Bluescreen(byte r, byte g, byte b) =>
        r == 0 && g == 0 && b == 255 ? ((byte)0, (byte)0, (byte)0, (byte)0) : (r, g, b, (byte)255);

    private static (byte, byte, byte, byte) Packed(ReadOnlySpan<byte> p, int rs, int rb, int gs, int gb, int bs, int bb, int @as, int ab)
    {
        int v = BinaryPrimitives.ReadUInt16LittleEndian(p);
        byte Channel(int shift, int bits)
        {
            var max = (1 << bits) - 1;
            return (byte)((((v >> shift) & max) * 255 + max / 2) / max);
        }
        return (Channel(rs, rb), Channel(gs, gb), Channel(bs, bb), ab == 0 ? (byte)255 : Channel(@as, ab));
    }

    // HDR values are clamped; no tone mapping.
    private static byte Half(ReadOnlySpan<byte> p, int at)
    {
        var value = (float)BinaryPrimitives.ReadHalfLittleEndian(p[at..]);
        return float.IsNaN(value) ? (byte)0 : (byte)(Math.Clamp(value, 0f, 1f) * 255f + 0.5f);
    }
}
