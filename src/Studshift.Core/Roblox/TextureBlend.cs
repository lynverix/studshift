namespace Studshift.Core.Roblox;

/// <summary>
/// Terrain blends two pictures by an amount stored per vertex. Roblox cannot, so the mixes in between are made as pictures
/// of their own and each piece of ground takes the nearest one.
/// </summary>
public static class TextureBlend
{
    /// <summary>Levels after the first picture alone (the last is the second picture alone): 4, 8 or 16.</summary>
    public const int UsualSteps = 8;

    public static bool Allowed(int steps) => steps is 4 or 8 or 16;

    /// <summary>The size of a picture holding all the mixes in between.</summary>
    public const int SharedSize = 1024;

    private const int Gutter = 8;

    // That picture is a grid with this many cells across and down.
    private static int Grid(int steps) => (int)Math.Ceiling(Math.Sqrt(steps - 1));

    /// <summary>Where a point of the picture for a level lies in the shared picture; u and v from 0 to 1 are one repeat.</summary>
    public static (double U, double V) Shared(int level, int steps, double u, double v)
    {
        var (grid, at) = (Grid(steps), level - 1);
        var cell = SharedSize / grid;
        double Along(int column, double t) => (column * cell + Gutter + Math.Clamp(t, 0, 1) * (cell - 2 * Gutter)) / SharedSize;
        return (Along(at % grid, u), Along(at / grid, v));
    }

    /// <summary>
    /// The mixes for levels 1 to steps - 1 in one picture, in order. Each is surrounded by its own repeat, so that
    /// filtering at its edge does not pick up its neighbour.
    /// </summary>
    public static byte[] Share(IReadOnlyList<(int Width, int Height, byte[] Rgba)> mixes)
    {
        var grid = Grid(mixes.Count + 1);
        var (cell, inside) = (SharedSize / grid, SharedSize / grid - 2 * Gutter);
        var result = new byte[SharedSize * SharedSize * 4];
        for (var i = 3; i < result.Length; i += 4) result[i] = 255;
        for (var at = 0; at < mixes.Count; at++)
        {
            var (width, height, rgba) = mixes[at];
            // The source pixels a pixel of the cell covers. Their average is taken, so that shrinking does not sparkle.
            (int From, int To) Span(int pixel, int length)
            {
                var from = (int)Math.Floor((pixel - Gutter) * (double)length / inside);
                return (from, Math.Max(from + 1, (int)Math.Floor((pixel - Gutter + 1) * (double)length / inside)));
            }
            for (var y = 0; y < cell; y++)
                for (var x = 0; x < cell; x++)
                {
                    var (across, down) = (Span(x, width), Span(y, height));
                    int red = 0, green = 0, blue = 0, count = 0;
                    for (var sy = down.From; sy < down.To; sy++)
                        for (var sx = across.From; sx < across.To; sx++, count++)
                        {
                            var from = ((sy % height + height) % height * width + (sx % width + width) % width) * 4;
                            (red, green, blue) = (red + rgba[from], green + rgba[from + 1], blue + rgba[from + 2]);
                        }
                    var to = ((at / grid * cell + y) * SharedSize + at % grid * cell + x) * 4;
                    (result[to], result[to + 1], result[to + 2]) = ((byte)(red / count), (byte)(green / count), (byte)(blue / count));
                }
        }
        return result;
    }

    /// <summary>
    /// The second picture laid over the first, at the larger size of the two. A blend picture moves the change to where its
    /// green says, as soft as its red says, which is how CS:S breaks the edge up.
    /// </summary>
    public static byte[] Mix((int Width, int Height, byte[] Rgba) first, (int Width, int Height, byte[] Rgba) second, double amount,
        (int Width, int Height, byte[] Rgba)? modulate = null)
    {
        var (width, height) = (Math.Max(first.Width, second.Width), Math.Max(first.Height, second.Height));
        var result = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                int At((int Width, int Height, byte[] Rgba) picture) => (y * picture.Height / height * picture.Width + x * picture.Width / width) * 4;
                var share = amount;
                if (modulate is { } m)
                {
                    double softness = m.Rgba[At(m)] / 255.0, middle = m.Rgba[At(m) + 1] / 255.0;
                    var (low, high) = (Math.Clamp(middle - softness, 0, 1), Math.Clamp(middle + softness, 0, 1));
                    var t = high > low ? Math.Clamp((amount - low) / (high - low), 0, 1) : amount >= low ? 1 : 0;
                    share = t * t * (3 - 2 * t);
                }
                var (a, b, at) = (At(first), At(second), (y * width + x) * 4);
                for (var c = 0; c < 3; c++) result[at + c] = (byte)Math.Round(first.Rgba[a + c] + (second.Rgba[b + c] - first.Rgba[a + c]) * share);
                result[at + 3] = 255;
            }
        return result;
    }
}
