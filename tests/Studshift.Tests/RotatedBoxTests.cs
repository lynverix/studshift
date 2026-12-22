using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class RotatedBoxTests
{
    [Fact]
    public void BoxTurnedHalfwayStaysOnePartDespiteSinglePrecisionPlanes()
    {
        // BSP planes are single precision, so a 45 degree normal is very slightly short of unit length.
        double d = 0.70710676f;
        Plane[] planes =
        [
            new(new Vec3(0, 0, 1), 2), new(new Vec3(0, 0, -1), 0),
            new(new Vec3(d, d, 0), 64), new(new Vec3(-d, -d, 0), 64),
            new(new Vec3(-d, d, 0), 80), new(new Vec3(d, -d, 0), 80),
        ];
        var (kind, parts) = PartDecomposer.Decompose(BrushBuilder.Build(planes)!);

        Assert.Equal(Decomposition.Box, kind);
        Assert.Single(parts);
    }
}
