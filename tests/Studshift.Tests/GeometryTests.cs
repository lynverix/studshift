using System.Xml.Linq;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class GeometryTests
{
    /// <summary>Convex solid from a cross-section in XY extruded from z = 0 to depth.</summary>
    public static List<Polygon> Prism(double depth, params (double X, double Y)[] section)
    {
        var planes = new List<Plane> { new(new Vec3(0, 0, 1), depth), new(new Vec3(0, 0, -1), 0) };
        for (var i = 0; i < section.Length; i++)
        {
            var (a, b) = (section[i], section[(i + 1) % section.Length]);
            var n = new Vec3(b.Y - a.Y, a.X - b.X, 0).Normalized(); // counter-clockwise input
            planes.Add(new Plane(n, n.Dot(new Vec3(a.X, a.Y, 0))));
        }
        return BrushBuilder.Build(planes)!;
    }

    private static bool Inside(RobloxPart p, Vec3 point)
    {
        var d = point - p.Position;
        double x = d.Dot(p.X), y = d.Dot(p.Y), z = d.Dot(p.Z);
        const double e = 1e-6;
        return Math.Abs(x) <= p.Size.X / 2 + e && Math.Abs(y) <= p.Size.Y / 2 + e && Math.Abs(z) <= p.Size.Z / 2 + e
            && p.Kind switch
            {
                PartKind.Wedge => y / p.Size.Y <= z / p.Size.Z + e,
                PartKind.CornerWedge => y / p.Size.Y <= Math.Min(x / p.Size.X, -z / p.Size.Z) + e,
                _ => true,
            };
    }

    // Solid decompositions must fill exactly the source volume.
    private static void AssertFills(List<Polygon> faces, List<RobloxPart> parts)
    {
        var random = new Random(1);
        var v = faces.SelectMany(f => f.Vertices).ToList();
        for (var i = 0; i < 4000; i++)
        {
            double Pick(Func<Vec3, double> axis) => v.Min(axis) + random.NextDouble() * (v.Max(axis) - v.Min(axis));
            var point = new Vec3(Pick(p => p.X), Pick(p => p.Y), Pick(p => p.Z));
            var margin = faces.Max(f => f.Normal.Dot(point - f.Vertices[0]));
            if (Math.Abs(margin) < 1e-4) continue;
            Assert.Equal(margin < 0, parts.Any(p => Inside(p, point)));
        }
        Assert.True(PartDecomposer.Protrusion(faces, parts) < 0.001);
    }

    [Theory]
    [InlineData(Decomposition.Box, 1, new double[] { 0, 0, 8, 0, 8, 2, 0, 2 })]
    [InlineData(Decomposition.Wedge, 1, new double[] { 0, 0, 8, 0, 8, 5 })]
    [InlineData(Decomposition.Prism, 2, new double[] { 0, 0, 10, 0, 4, 5 })]
    [InlineData(Decomposition.Prism, 3, new double[] { 0, 0, 10, 0, 8, 5, 2, 5 })]
    public void SolidShapesFillTheBrush(Decomposition kind, int count, double[] xy)
    {
        var faces = Prism(6, [.. xy.Chunk(2).Select(c => (c[0], c[1]))]);
        var (actual, parts) = PartDecomposer.Decompose(faces);
        Assert.Equal(kind, actual);
        Assert.True(parts.Count <= count * 2 && parts.Count >= 1);
        AssertFills(faces, parts);
    }

    [Fact]
    public void ARegularPrismIsOneBlockForEachPairOfSides()
    {
        var faces = Prism(6, [.. Enumerable.Range(0, 16).Select(i => (8 * Math.Cos(i * Math.PI / 8), 8 * Math.Sin(i * Math.PI / 8)))]);
        var (kind, parts) = PartDecomposer.Decompose(faces);

        Assert.Equal(Decomposition.Prism, kind);
        Assert.Equal(8, parts.Count);
        Assert.All(parts, p => Assert.Equal(PartKind.Block, p.Kind));
        AssertFills(faces, parts);
    }

    [Fact]
    public void AnUprightPillarIsOneCylinderAndALyingOneKeepsItsSides()
    {
        var lying = Prism(6, [.. Enumerable.Range(0, 16).Select(i => (8 * Math.Cos(i * Math.PI / 8), 8 * Math.Sin(i * Math.PI / 8)))]);
        // The same prism with its axis turned from Z to Y.
        List<Polygon> upright = [.. lying.Select(f => new Polygon(Turn(f.Normal), [.. f.Vertices.Select(Turn)]))];
        static Vec3 Turn(Vec3 v) => new(v.X, v.Z, -v.Y);

        var (kind, parts) = PartDecomposer.Decompose(upright);

        Assert.Equal(Decomposition.Cylinder, kind);
        var pillar = Assert.Single(parts);
        Assert.Equal(6, pillar.Size.X, 6);
        Assert.InRange(pillar.Size.Y, 16 * Math.Cos(Math.PI / 16), 16);
        Assert.Equal(1, Math.Abs(pillar.X.Y), 6);
        Assert.InRange(PartDecomposer.Protrusion(upright, parts), 0, 0.15);
        Assert.Equal(8, PartDecomposer.Decompose(lying).Parts.Count);
    }

    [Fact]
    public void ABoxLeftSlightlyOutOfSquareByRoundingIsStillOnePart()
    {
        var faces = BrushBuilder.Build(
        [
            new(new Vec3(1, 3e-5, 3e-5).Normalized(), 40), new(new Vec3(-1, 0, 0), 0), new(new Vec3(0, 1, 0), 8),
            new(new Vec3(0, -1, 0), 0), new(new Vec3(0, 0, 1), 6), new(new Vec3(0, 0, -1), 0),
        ])!;
        var (_, parts) = PartDecomposer.Decompose(faces);

        Assert.Single(parts);
        Assert.True(PartDecomposer.Protrusion(faces, parts) <= 0.01);
    }

    // Surf ramp: right-triangle cross-section in XY extruded along Z, with angled (mitred) ends.
    private static List<Polygon> Mitred(bool both) => BrushBuilder.Build(
    [
        new(new Vec3(0, -1, 0), 0), new(new Vec3(-1, 0, 0), 0), new(new Vec3(3, 2, 0).Normalized(), 24 / Math.Sqrt(13)),
        both ? new(new Vec3(1, 0, -1).Normalized(), 0) : new(new Vec3(0, 0, -1), 0),
        new(new Vec3(1, 0, 1).Normalized(), 40 / Math.Sqrt(2)),
    ])!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MitredRampsAreFilledExactlyWithCornerWedges(bool both)
    {
        var faces = Mitred(both);
        var (kind, parts) = PartDecomposer.Decompose(faces);
        Assert.Equal(Decomposition.Mitred, kind);
        Assert.Contains(parts, p => p.Kind == PartKind.CornerWedge);
        AssertFills(faces, parts);
    }

    [Fact]
    public void ShellNeverProtrudesAndCoversFaces()
    {
        // A box with one corner sliced off has no solid decomposition here.
        var faces = BrushBuilder.Build(
        [
            new(new Vec3(1, 0, 0), 8), new(new Vec3(-1, 0, 0), 0), new(new Vec3(0, 1, 0), 8), new(new Vec3(0, -1, 0), 0),
            new(new Vec3(0, 0, 1), 8), new(new Vec3(0, 0, -1), 0), new(new Vec3(1, 1, 1).Normalized(), 20 / Math.Sqrt(3)),
        ])!;
        var (kind, parts) = PartDecomposer.Decompose(faces);
        Assert.Equal(Decomposition.Shell, kind);
        Assert.True(PartDecomposer.Protrusion(faces, parts) < 1e-6);
        // A mitre cut the other way leaves a piece no Roblox primitive fills, with acute edges.
        var reverse = BrushBuilder.Build(
        [
            new(new Vec3(0, -1, 0), 0), new(new Vec3(-1, 0, 0), 0), new(new Vec3(3, 2, 0).Normalized(), 24 / Math.Sqrt(13)),
            new(new Vec3(-1, 0, -1).Normalized(), 0), new(new Vec3(0, 0, 1), 40),
        ])!;
        var (reverseKind, reverseParts) = PartDecomposer.Decompose(reverse);
        Assert.Equal(Decomposition.Shell, reverseKind);
        Assert.True(PartDecomposer.Protrusion(reverse, reverseParts) < 1e-6);
        Assert.All(faces, f =>
        {
            var centre = f.Vertices.Aggregate((a, b) => a + b) / f.Vertices.Count;
            Assert.Contains(parts, p => Inside(p, centre - f.Normal * 0.001));
        });
    }

    // A ramp whose ends are cut at different angles, as on a curve, with a leaning underside so it has to be a shell.
    [Fact]
    public void ARampWithSlantedEndsHasFewSeamsAndNothingLevelWithItsEdges()
    {
        var up = new Vec3(0, 3, 4).Normalized();
        var faces = BrushBuilder.Build(
        [
            new(up, 8), new(new Vec3(0, -1, 0.1).Normalized(), 4), new(new Vec3(0, 0, -1), 6), new(new Vec3(0, -0.2, 1).Normalized(), 14),
            new(new Vec3(-1, 0, 0.3).Normalized(), 30), new(new Vec3(1, 0, 0.2).Normalized(), 30),
        ])!;
        var ramp = faces.MaxBy(f => f.Normal.Dot(up))!;
        var parts = PartDecomposer.Shell(faces);

        // Pieces with a whole side in the ramp's surface, not just an edge.
        var level = parts.Where(p => p.Corners().Count(c => Math.Abs((c - ramp.Vertices[0]).Dot(ramp.Normal)) < 1e-6) >= 3).ToList();
        Assert.InRange(level.Count, 1, 3);
        Assert.True(PartDecomposer.Protrusion(faces, parts) < 1e-6);
        var centre = ramp.Vertices.Aggregate((a, b) => a + b) / ramp.Vertices.Count;
        Assert.All(ramp.Vertices, v => Assert.Contains(level, p => Inside(p, v + (centre - v) * 0.01 - ramp.Normal * 0.001)));
    }

    [Fact]
    public void ExporterAcceptsAnotherCollisionStrategy()
    {
        var map = Core.Formats.Vmf.Parse(Fixtures.CubeVmf(), "cube");
        var (_, report) = CollisionExporter.Export(map, new CoordinateTransform(1),
            strategy: faces => (Decomposition.Shell, PartDecomposer.Shell(faces)));
        Assert.Equal((6, 1), (report.Parts, report.Shapes["Shell"]));
    }

    [Fact]
    public void TransformPreservesHandednessAndScale()
    {
        var t = new CoordinateTransform(CoordinateTransform.StrafesNet);
        Assert.Equal(new Vec3(64, 0, 0), t.Point(new Vec3(1024, 0, 0)));
        Assert.Equal(new Vec3(0, 1, -2), t.Point(new Vec3(0, 32, 16)));
        Assert.Equal(1.0 / 12, CoordinateTransform.ParseScale("source2roblox"));
        Assert.Equal(1.0 / 16, CoordinateTransform.ParseScale("1/16"));
        foreach (var bad in new[] { "0", "-1", "1/0", "x" })
            Assert.Throws<FormatException>(() => CoordinateTransform.ParseScale(bad));
    }

    private static MapBrush Brush(string material, int contents = 0, string? className = null) => new(1,
        [new MapSide(new Plane(new Vec3(1, 0, 0), 1), material)], contents,
        className is null ? null : new MapEntity([KeyValuePair.Create("classname", className)]));

    [Theory]
    [InlineData("wood/a", 0, null, "Collision")]
    [InlineData("TOOLS/TOOLSNODRAW", 0, null, "Nodraw")]
    [InlineData("tools/toolsplayerclip", 0, null, "Clips")]
    [InlineData("tools/toolstrigger", 0, "trigger_teleport", "Triggers")]
    [InlineData("tools/toolshint", 0, null, null)]
    [InlineData("wood/a", Contents.Water, null, "Water")]
    [InlineData("wood/a", Contents.PlayerClip, null, "Clips")]
    [InlineData("wood/a", Contents.MonsterClip, null, "NpcClips")]
    [InlineData("wood/a", Contents.Solid, "func_illusionary", "NonSolid")]
    public void Classifies(string material, int contents, string? className, string? expected) =>
        Assert.Equal(expected, CollisionExporter.Classify(Brush(material, contents, className)).Category);

    [Theory]
    [InlineData("1", "NonSolid")]
    [InlineData("2", "Collision")]
    [InlineData("0", "Collision")]
    public void FuncBrushSolidityIsRespected(string solidity, string expected)
    {
        var brush = Brush("wood/a", Contents.Solid) with
        {
            Entity = new MapEntity([KeyValuePair.Create("classname", "func_brush"), KeyValuePair.Create("Solidity", solidity)]),
        };
        Assert.Equal(expected, CollisionExporter.Classify(brush).Category);
    }

    [Fact]
    public void WriterProducesPartsAttributesAndNoScripts()
    {
        var map = Core.Formats.Vmf.Parse(Fixtures.CubeVmf(), "cube");
        var (root, report) = CollisionExporter.Export(map, new CoordinateTransform(1.0 / 16));
        var stream = new MemoryStream();
        RobloxModelWriter.Write(stream, root);
        stream.Position = 0;
        var xml = XDocument.Load(stream);
        Assert.Equal(1, report.Exported);
        Assert.DoesNotContain(xml.Descendants("Item"), i => i.Attribute("class")!.Value.Contains("Script"));
        Assert.All(xml.Descendants("bool").Where(e => e.Attribute("name")!.Value == "CastShadow"), e => Assert.Equal("false", e.Value));
        var size = xml.Descendants("Vector3").Last(); // the origin marker comes first
        Assert.Equal("8", size.Element("X")!.Value);
        var blob = RobloxModelWriter.SerializeAttributes([KeyValuePair.Create("a b", "v"), KeyValuePair.Create("a_b", "w")]);
        Assert.Equal([2, 0, 0, 0, 3, 0, 0, 0, (byte)'a', (byte)'_', (byte)'b', 2, 1, 0, 0, 0, (byte)'v'], blob[..17]);
    }
}
