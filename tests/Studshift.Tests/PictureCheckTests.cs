using Studshift.Core.Imaging;

namespace Studshift.Tests;

public class PictureCheckTests
{
    [Theory]
    [InlineData("follow me twitch.tv/someone", true)]
    [InlineData("WWW . example", true)]
    [InlineData("my-site. com", true)]
    [InlineData("Incl. 9g Added Sugars, Incl. gg", false)]
    [InlineData("STAGE 2. Good luck, surf map by nova", false)]
    public void FindsLinks(string text, bool link) => Assert.Equal(link, PictureCheck.FindLink(text) != null);

    private static byte[] Picture(int marks)
    {
        var gray = Enumerable.Repeat((byte)255, 100 * 100).ToArray();
        foreach (var (left, top) in new[] { (8, 8), (64, 8), (8, 64) }.Take(marks))
            for (var y = 0; y < 28; y++)
                for (var x = 0; x < 28; x++)
                    if (Math.Max(Math.Abs(x / 4 - 3), Math.Abs(y / 4 - 3)) != 2) gray[(top + y) * 100 + left + x] = 0;
        return gray;
    }

    [Fact]
    public void ThreeFinderMarksAreAQrCode()
    {
        Assert.True(PictureCheck.HasQrCode(Picture(3), 100, 100));
        Assert.True(PictureCheck.HasQrCode(Picture(3).Select(g => (byte)(255 - g)).ToArray(), 100, 100));
        Assert.False(PictureCheck.HasQrCode(Picture(2), 100, 100));
        var tall = Picture(3);
        Assert.True(PictureCheck.HasQrCode(Enumerable.Range(0, 100 * 150).Select(i => tall[i / 100 * 2 / 3 * 100 + i % 100]).ToArray(), 100, 150));
    }

    [Fact]
    public void ReadsBackWhatItWrites()
    {
        var rgba = Enumerable.Range(0, 5 * 3 * 4).Select(i => (byte)(i * 37)).ToArray();
        var (width, height, read) = Png.Decode(Png.Encode(5, 3, rgba));
        Assert.Equal((5, 3), (width, height));
        Assert.Equal(rgba, read);
    }
}
