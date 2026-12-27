using Studshift.Core.Geometry;

namespace Studshift.Core.Formats;

/// <summary>
/// The light CS:S gives a model that has no baked light of its own: the ambient samples stored for the leaf it stands
/// in, plus the map's lamps and sun that reach it. Values are linear, on the same scale as the lightmaps.
/// </summary>
public sealed class BspLight
{
    private const int Surface = 0, Spot = 2, Sun = 3, Quake = 4, SkyAmbient = 5;
    private const double Faintest = 0.004;

    private sealed record Lamp(Vec3 Origin, Vec3 Intensity, Vec3 Normal, int Type, double Inner, double Outer, double Exponent,
        double Radius, double Constant, double Linear, double Quadratic);

    private readonly Bsp _bsp;
    private readonly List<Lamp> _lamps = [];

    internal BspLight(Bsp bsp, byte[] lamps, int size)
    {
        _bsp = bsp;
        var shift = size - 88;
        double F(int at) => BitConverter.ToSingle(lamps, at);
        Vec3 V(int at) => new(F(at), F(at + 4), F(at + 8));
        for (var at = 0; at + size <= lamps.Length; at += size)
        {
            var rest = at + shift;
            var (type, style, flags) = (BitConverter.ToInt32(lamps, rest + 40), BitConverter.ToInt32(lamps, rest + 44), BitConverter.ToInt32(lamps, rest + 76));
            // Flickering lamps are left out, and some are already part of the ambient samples.
            if (type is < Surface or >= SkyAmbient || style != 0 || (flags & 1) != 0) continue;
            _lamps.Add(new Lamp(V(at), V(at + 12), V(at + 24), type, F(rest + 48), F(rest + 52), F(rest + 56),
                F(rest + 60), F(rest + 64), F(rest + 68), F(rest + 72)));
        }
    }

    /// <summary>The light at a point, for any direction a surface there may face. Null where the map stores none.</summary>
    public Func<Vec3, Vec3>? At(Vec3 point)
    {
        if (_bsp.OpenPointNear(point) is { } open) point = open;
        if (_bsp.AmbientCube(point) is not { } cube) return null;

        var direct = new List<(Vec3 Towards, Vec3 Light)>();
        foreach (var lamp in _lamps)
        {
            var towards = lamp.Type == Sun ? lamp.Normal * -1 : lamp.Origin - point;
            var distance = towards.Length;
            if (distance < 1e-6) continue;
            towards /= distance;
            var strength = Strength(lamp, towards, distance);
            if (strength * Math.Max(lamp.Intensity.X, Math.Max(lamp.Intensity.Y, lamp.Intensity.Z)) < Faintest) continue;
            if (lamp.Type == Sun ? _bsp.SeesSky(point, towards) : _bsp.Hit(point, lamp.Origin) is null) direct.Add((towards, lamp.Intensity * strength));
        }
        return normal =>
        {
            var light = cube[normal.X < 0 ? 1 : 0] * (normal.X * normal.X) + cube[normal.Y < 0 ? 3 : 2] * (normal.Y * normal.Y)
                + cube[normal.Z < 0 ? 5 : 4] * (normal.Z * normal.Z);
            foreach (var (towards, colour) in direct) light += colour * Math.Max(0, normal.Dot(towards));
            return light;
        };
    }

    private static double Strength(Lamp lamp, Vec3 towards, double distance)
    {
        if (lamp.Type == Sun) return 1;
        if (lamp.Radius > 0 && distance > lamp.Radius) return 0;
        var facing = -towards.Dot(lamp.Normal);
        if (lamp.Type == Surface) return Math.Max(0, facing) / (distance * distance);
        if (lamp.Type == Quake) return Math.Max(0, lamp.Linear - distance);
        var fade = lamp.Constant + lamp.Linear * distance + lamp.Quadratic * distance * distance;
        if (fade <= 0) return 0;
        if (lamp.Type != Spot) return 1 / fade;
        if (facing <= lamp.Outer) return 0;
        var edge = facing >= lamp.Inner || lamp.Inner <= lamp.Outer ? 1
            : Math.Pow((facing - lamp.Outer) / (lamp.Inner - lamp.Outer), lamp.Exponent > 0 ? lamp.Exponent : 1);
        return facing * edge / fade;
    }
}

public sealed partial class Bsp
{
    private const int LumpWorldLights = 15, LumpWorldLightsHdr = 54, LumpAmbientIndexHdr = 51, LumpAmbientIndex = 52,
        LumpAmbientHdr = 55, LumpAmbient = 56;

    private byte[]? _leafs, _ambient;
    private (int First, int Count)[]? _ambientOf;

    /// <summary>The light models stand in.</summary>
    public BspLight ModelLight()
    {
        var hdr = Lump(LumpLighting).Length == 0 && Lump(LumpLightingHdr).Length > 0;
        _leafs = Lump(LumpLeafs).ToArray();
        _ambient = Lump(hdr ? LumpAmbientHdr : LumpAmbient).ToArray();
        var index = Lump(hdr ? LumpAmbientIndexHdr : LumpAmbientIndex);
        _ambientOf = new (int, int)[index.Length / 4];
        var next = 0;
        for (var i = 0; i < _ambientOf.Length; i++)
        {
            var (count, first) = (UShort(index, i * 4), (int)UShort(index, i * 4 + 2));
            // Samples lie in leaf order, but their stored number starts again at 0 after 65,535.
            if (count > 0)
            {
                while (first + 65536 <= next) first += 65536;
                next = first + count;
            }
            _ambientOf[i] = (first, count);
        }
        return new BspLight(this, Lump(hdr ? LumpWorldLightsHdr : LumpWorldLights).ToArray(), IsGlobalOffensive ? 100 : 88);
    }

    // Light from +X, -X, +Y, -Y, +Z and -Z.
    internal Vec3[]? AmbientCube(Vec3 point)
    {
        if (_leafs is null || Lump(LumpNodes).Length < 32) return null;
        var leaf = LeafAt(point);
        // Old maps keep one cube in the leaf itself.
        if (_ambientOf!.Length == 0) return LeafSize == 56 && (leaf + 1) * 56 <= _leafs.Length ? Cube(_leafs, leaf * 56 + 30) : null;
        if (leaf >= _ambientOf.Length) return null;
        // A leaf without samples names another one to borrow from.
        if (_ambientOf[leaf] is { Count: 0, First: > 0 } borrowed && borrowed.First < _ambientOf.Length) leaf = borrowed.First;
        var (first, count) = _ambientOf[leaf];
        if (count == 0 || (first + count) * 28 > _ambient!.Length) return null;

        var bounds = _leafs.AsSpan(leaf * LeafSize + 8, 12);
        var (low, high) = (new double[3], new double[3]);
        for (var i = 0; i < 3; i++) (low[i], high[i]) = ((short)UShort(bounds, i * 2), (short)UShort(bounds, 6 + i * 2));
        var (sum, total) = (new Vec3[6], 0.0);
        for (var n = first; n < first + count; n++)
        {
            double Place(int axis) => low[axis] + (high[axis] - low[axis]) * _ambient[n * 28 + 24 + axis] / 255;
            var away = new Vec3(Place(0), Place(1), Place(2)) - point;
            var weight = 1 / (away.Dot(away) + 1);
            var cube = Cube(_ambient, n * 28);
            for (var i = 0; i < 6; i++) sum[i] += cube[i] * weight;
            total += weight;
        }
        return [.. sum.Select(c => c / total)];

        // Unlike lightmaps, these are not divided by 255: they already run from 0 to 1.
        static Vec3[] Cube(byte[] data, int at) => [.. Enumerable.Range(0, 6).Select(i => at + i * 4)
            .Select(c => new Vec3(data[c], data[c + 1], data[c + 2]) * Math.Pow(2, (sbyte)data[c + 3]))];
    }

    private bool IsSolidLeaf(int leaf) => (Int(_leafs, leaf * LeafSize) & 1) != 0;

    /// <summary>The point itself, or one a little way off when it lies inside a wall or the ground.</summary>
    internal Vec3? OpenPointNear(Vec3 point)
    {
        if (_leafs is null || Lump(LumpNodes).Length < 32) return null;
        if (!IsSolidLeaf(LeafAt(point))) return point;
        foreach (var step in new[] { 8, 24, 64 })
            foreach (var way in new Vec3[] { new(0, 0, 1), new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, -1) })
                if (!IsSolidLeaf(LeafAt(point + way * step))) return point + way * step;
        return null;
    }

    /// <summary>Where a line first enters solid world geometry, or null when nothing is in its way.</summary>
    internal Vec3? Hit(Vec3 from, Vec3 to)
    {
        return Along(0, from, to, 0);

        Vec3? Along(int node, Vec3 a, Vec3 b, int depth)
        {
            if (node < 0) return IsSolidLeaf(-1 - node) ? a : null;
            var nodes = Lump(LumpNodes);
            var planes = Lump(LumpPlanes);
            if (depth > nodes.Length / 32) throw new InvalidDataException("BSP model tree contains a cycle.");
            var p = Int(nodes, node * 32) * 20;
            var normal = new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8));
            var (da, db) = (a.Dot(normal) - Float(planes, p + 12), b.Dot(normal) - Float(planes, p + 12));
            var (front, back) = (Int(nodes, node * 32 + 4), Int(nodes, node * 32 + 8));
            if (da >= 0 && db >= 0) return Along(front, a, b, depth + 1);
            if (da < 0 && db < 0) return Along(back, a, b, depth + 1);
            var middle = a + (b - a) * (da / (da - db));
            return Along(da >= 0 ? front : back, a, middle, depth + 1) ?? Along(da >= 0 ? back : front, middle, b, depth + 1);
        }
    }

    /// <summary>True when the first thing in that direction is a sky wall, or nothing at all.</summary>
    internal bool SeesSky(Vec3 from, Vec3 towards)
    {
        if (Hit(from, from + towards * 65536) is not { } hit) return true;
        hit += towards * 0.5;
        var leafBrushes = Lump(LumpLeafBrushes);
        var brushes = Lump(LumpBrushes);
        var sides = Lump(LumpBrushSides);
        var planes = Lump(LumpPlanes);
        var texinfo = Lump(LumpTexInfo);
        var leaf = LeafAt(hit) * LeafSize;
        var (first, count) = (UShort(_leafs, leaf + 24), UShort(_leafs, leaf + 26));
        for (var i = first; i < first + count; i++)
        {
            var brush = UShort(leafBrushes, i * 2) * 12;
            var (side, end) = (Int(brushes, brush), Int(brushes, brush) + Int(brushes, brush + 4));
            var (inside, sky) = (true, false);
            for (; side < end; side++)
            {
                var p = UShort(sides, side * 8) * 20;
                inside &= hit.Dot(new Vec3(Float(planes, p), Float(planes, p + 4), Float(planes, p + 8))) - Float(planes, p + 12) <= 1;
                var info = (short)UShort(sides, side * 8 + 2);
                sky |= info >= 0 && (Int(texinfo, info * 72 + 64) & SkySurface) != 0;
            }
            if (inside && sky) return true;
        }
        return false;
    }
}
