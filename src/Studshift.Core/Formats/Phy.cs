using System.Buffers.Binary;
using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>
/// Model collision (.phy): IVP compact surfaces made of convex ledges. Each ledge is returned as
/// its bounding planes in Source units, model space.
/// </summary>
public static class Phy
{
    private const double InchesPerMetre = 1 / 0.0254;

    public static List<List<Plane>> Parse(byte[] data)
    {
        if (data.Length < 16 || Int(data, 0) != 16) throw new InvalidDataException("Not a PHY file.");
        var solids = Int(data, 8);
        var pieces = new List<List<Plane>>();
        var at = 16;
        for (var i = 0; i < solids; i++)
        {
            var size = Int(data, at);
            var start = at + 4;
            if (size <= 0 || start + size > data.Length) throw new InvalidDataException("Truncated PHY solid.");
            // Newer files wrap the compact surface in a 28 byte "VPHY" header.
            var surface = data.AsSpan(start, 4).SequenceEqual("VPHY"u8) ? start + 28 : start;
            ReadTree(data, surface + Int(data, surface + 32), pieces);
            at = start + size;
        }
        return pieces;
    }

    private static void ReadTree(byte[] data, int root, List<List<Plane>> pieces)
    {
        var pending = new Stack<int>([root]);
        for (var visited = 0; pending.TryPop(out var node); visited++)
        {
            if (visited > data.Length / 28) throw new InvalidDataException("PHY ledge tree contains a cycle.");
            var right = Int(data, node);
            if (right == 0) pieces.Add(ReadLedge(data, node + Int(data, node + 4)));
            else
            {
                pending.Push(node + right);
                pending.Push(node + 28);
            }
        }
    }

    private static List<Plane> ReadLedge(byte[] data, int ledge)
    {
        var points = ledge + Int(data, ledge);
        var triangles = BinaryPrimitives.ReadUInt16LittleEndian(Slice(data, ledge + 12, 2));
        var faces = new List<(Vec3 A, Vec3 B, Vec3 C)>(triangles);
        for (var t = 0; t < triangles; t++)
        {
            var edges = ledge + 16 + t * 16 + 4;
            Vec3 Corner(int i)
            {
                var p = points + (Int(data, edges + i * 4) & 0xFFFF) * 16;
                // IVP is in metres with (x, -z, y) relative to Source.
                return new Vec3(Float(data, p), Float(data, p + 8), -Float(data, p + 4)) * InchesPerMetre;
            }
            faces.Add((Corner(0), Corner(1), Corner(2)));
        }

        var all = faces.SelectMany(f => new[] { f.A, f.B, f.C }).ToList();
        var centre = all.Aggregate(default(Vec3), (a, b) => a + b) / Math.Max(all.Count, 1);
        var planes = new List<Plane>();
        foreach (var (a, b, c) in faces)
        {
            var normal = (b - a).Cross(c - a);
            if (normal.Length < 1e-6) continue;
            normal = normal.Normalized();
            if (normal.Dot(centre - a) > 0) normal = -normal;
            var plane = new Plane(normal, normal.Dot(a));
            if (!planes.Any(p => p.Normal.Dot(normal) > 1 - 1e-6 && Math.Abs(p.Distance - plane.Distance) < 0.01))
                planes.Add(plane);
        }
        return planes;
    }

    private static ReadOnlySpan<byte> Slice(byte[] data, int at, int length) =>
        at >= 0 && at <= data.Length - length ? data.AsSpan(at, length) : throw new InvalidDataException("Corrupt PHY data.");

    private static int Int(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(Slice(data, at, 4));
    private static float Float(byte[] data, int at) => BinaryPrimitives.ReadSingleLittleEndian(Slice(data, at, 4));
}
