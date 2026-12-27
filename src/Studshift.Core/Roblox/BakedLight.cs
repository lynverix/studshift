using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>Carries the light CS:S baked onto a face over to vertex colours, which Roblox multiplies with the texture.</summary>
public static class BakedLight
{
    public const int MostDetail = 5, UsualDetail = 2;

    /// <summary>Largest colour error allowed before a surface is cut finer. Each step up halves it, for many more triangles.</summary>
    private static double Tolerance(int detail) => 0.12 / Math.Pow(2, Math.Clamp(detail, 1, MostDetail) - 1);

    /// <summary>
    /// Takes a display colour and brightens its shadows and midtones. The exact values looked far darker in
    /// Roblox than the map does in game, so this is a judgement by eye, not something CS:S does.
    /// </summary>
    public static double Lift(double display) => Math.Pow(Math.Clamp(display, 0, 1), 0.75);

    /// <summary>Linear light as the display colour used for it.</summary>
    public static Vec3 Shown(Vec3 light)
    {
        static double One(double c) => Lift(Math.Pow(Math.Clamp(c, 0, 1), 1 / 2.2));
        return new Vec3(One(light.X), One(light.Y), One(light.Z));
    }

    /// <summary>The colour at a luxel position, in display space.</summary>
    public static Vec3 At(Lightmap map, double s, double t)
    {
        s = Math.Clamp(s, 0, map.Width - 1);
        t = Math.Clamp(t, 0, map.Height - 1);
        var (i, j) = ((int)s, (int)t);
        var (i1, j1) = (Math.Min(i + 1, map.Width - 1), Math.Min(j + 1, map.Height - 1));
        var low = Mix(Sample(map, i, j), Sample(map, i1, j), s - i);
        return Mix(low, Mix(Sample(map, i, j1), Sample(map, i1, j1), s - i), t - j);
    }

    /// <summary>Luxel rectangles, each near enough to a smooth blend of its four corners.</summary>
    public static List<(int S0, int T0, int S1, int T1)> Cells(Lightmap map, int detail = UsualDetail)
    {
        var tolerance = Tolerance(detail);
        var cells = new List<(int, int, int, int)>();
        Split(0, 0, map.Width - 1, map.Height - 1);
        return cells;

        void Split(int s0, int t0, int s1, int t1)
        {
            if ((s1 - s0 > 1 || t1 - t0 > 1) && Uneven(s0, t0, s1, t1))
            {
                if (s1 - s0 >= t1 - t0) { Split(s0, t0, (s0 + s1) / 2, t1); Split((s0 + s1) / 2, t0, s1, t1); }
                else { Split(s0, t0, s1, (t0 + t1) / 2); Split(s0, (t0 + t1) / 2, s1, t1); }
            }
            else cells.Add((s0, t0, s1, t1));
        }

        bool Uneven(int s0, int t0, int s1, int t1)
        {
            Vec3 a = Sample(map, s0, t0), b = Sample(map, s1, t0), c = Sample(map, s0, t1), d = Sample(map, s1, t1);
            for (var j = t0; j <= t1; j++)
                for (var i = s0; i <= s1; i++)
                {
                    var (x, y) = ((double)(i - s0) / Math.Max(1, s1 - s0), (double)(j - t0) / Math.Max(1, t1 - t0));
                    var error = Sample(map, i, j) - Mix(Mix(a, b, x), Mix(c, d, x), y);
                    if (Math.Max(Math.Abs(error.X), Math.Max(Math.Abs(error.Y), Math.Abs(error.Z))) > tolerance) return true;
                }
            return false;
        }
    }

    /// <summary>
    /// Turns a four-cornered piece so that it is split between the two opposite corners that are most alike. The split then
    /// runs along the edge of a slanted shadow, which would otherwise look like stairs.
    /// </summary>
    public static List<T> AlongShadow<T>(List<T> piece, Func<T, Vec3> light) => piece.Count == 4
        && (light(piece[1]) - light(piece[3])).Length < (light(piece[0]) - light(piece[2])).Length - 1e-6
        ? [piece[1], piece[2], piece[3], piece[0]] : piece;

    private static Vec3 Mix(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    private static Vec3 Sample(Lightmap map, int s, int t)
    {
        map.Display ??= [.. map.Samples.Select(Shown)];
        return map.Display[t * map.Width + s];
    }
}
