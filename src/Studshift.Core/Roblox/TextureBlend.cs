namespace Studshift.Core.Roblox;

/// <summary>
/// Terrain blends two pictures by an amount stored per vertex. Roblox cannot, so the mixes in between are made as pictures
/// of their own and each piece of ground takes the nearest one.
/// </summary>
public static class TextureBlend
{
    /// <summary>Levels after the first picture alone; the last is the second picture alone.</summary>
    public const int Steps = 4;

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
