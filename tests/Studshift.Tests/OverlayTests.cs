using Studshift.Core.Formats;
using Studshift.Core.Geometry;

namespace Studshift.Tests;

public class OverlayTests
{
    [Fact]
    public void OverlayBecomesAQuadLiftedOffItsSurface()
    {
        var overlay = new byte[352];
        var data = new BinaryWriter(new MemoryStream(overlay));
        data.Seek(264, SeekOrigin.Begin);
        foreach (var f in new float[]
        {
            0, 1, 0, 1,                     // u0 u1 v0 v1
            -8, -4, 1, -8, 4, 0, 8, 4, 0, 8, -4, 0, // points; z of the first three is the U axis
            100, 200, 300,                  // origin
            0, 0, 1,                        // normal
        }) data.Write(f);

        var file = new MemoryStream();
        var bsp = new BinaryWriter(file);
        bsp.Write("VBSP"u8);
        bsp.Write(20);
        for (var lump = 0; lump < 64; lump++)
        {
            bsp.Write(lump == 45 ? 1036 : 0);
            bsp.Write(lump == 45 ? overlay.Length : 0);
            bsp.Write(0L);
        }
        bsp.Write(0);
        bsp.Write(overlay);

        var face = Assert.Single(Bsp.Parse(file.ToArray()).Overlays());

        Assert.Equal([new Vec3(92, 196, 301), new Vec3(92, 204, 301), new Vec3(108, 204, 301), new Vec3(108, 196, 301)], face.Vertices);
        Assert.Equal([(0, 0), (0, 1), (1, 1), (1, 0)], face.Uvs);
        Assert.Equal(new Vec3(0, 0, 1), face.Normal);
    }
}
