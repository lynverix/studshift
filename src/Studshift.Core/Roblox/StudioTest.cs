using System.Globalization;
using System.Text;
using Studshift.Core.Geometry;

namespace Studshift.Core.Roblox;

/// <summary>
/// One surf ramp built several ways, for comparing collision in Roblox Studio. The ramp is
/// 1024 units long on a 256 × 384 unit triangle (56.3°), so 64 × 16 × 24 studs at 1/16.
/// </summary>
public static class StudioTest
{
    public const double LaneSpacing = 40, Lift = 5;
    private const double Length = 1024, Base = 256, Height = 384;
    private static readonly Vec3 Slope = new Vec3(0, Height, Base).Normalized();

    public static (RobloxInstance Model, Dictionary<string, byte[]> Meshes) Build()
    {
        var transform = new CoordinateTransform(CoordinateTransform.StrafesNet);
        var root = new RobloxInstance("Model", "StudshiftStudioTest");
        var whole = Ramp(0, Length, mitred: false, transform);
        var mitred = Ramp(0, Length, mitred: true, transform);

        Lane("A_Wedge", PartDecomposer.Decompose(whole).Parts);
        Lane("B_Shell", PartDecomposer.Shell(whole));
        Lane("C_EightSegments", [.. Enumerable.Range(0, 8).SelectMany(i =>
            PartDecomposer.Decompose(Ramp(i * Length / 8, (i + 1) * Length / 8, false, transform)).Parts)]);
        Lane("D_Mitred", PartDecomposer.Decompose(mitred).Parts);
        Lane("E_MeshPart", []);

        root.Children.Add(new RobloxInstance("Part", "Floor")
        {
            Part = new RobloxPart(PartKind.Block, new Vec3(100, 1, 220), new Vec3(32, -0.5, 72), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
        });
        return (root, new() { ["ramp.obj"] = Obj(whole), ["mitred_ramp.obj"] = Obj(mitred) });

        void Lane(string name, List<RobloxPart> parts)
        {
            var index = root.Children.Count;
            var offset = new Vec3(0, Lift, index * LaneSpacing);
            var lane = new RobloxInstance("Model", name);
            var point = transform.Point(new Vec3(0, 0, Height)) + offset;
            lane.Attributes.Add(new("ExpectedNormal", Text(CoordinateTransform.Direction(Slope))));
            lane.Attributes.Add(new("ExpectedPoint", Text(point)));
            lane.Children.AddRange(parts.Select((p, i) => new RobloxInstance(CollisionExporter.ClassName(p), $"{name}_{i}")
            {
                Part = p with { Position = p.Position + offset },
            }));
            // Unanchored ball: drops onto the slope when the place is played.
            lane.Children.Add(new RobloxInstance("Part", "Probe")
            {
                Anchored = false, Shape = 0, Color = (255, 80, 80),
                Part = new RobloxPart(PartKind.Block, new Vec3(2, 2, 2), new Vec3(8, 40, -6) + offset, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)),
            });
            root.Children.Add(lane);
        }
    }

    private static List<Polygon> Ramp(double from, double to, bool mitred, CoordinateTransform transform)
    {
        var end = mitred ? new Vec3(1, 0, 1).Normalized() : new Vec3(1, 0, 0);
        return [.. BrushBuilder.Build(
        [
            new(new Vec3(0, 0, -1), 0), new(new Vec3(0, -1, 0), 0), new(Slope, Slope.Z * Height),
            new(new Vec3(-1, 0, 0), -from), new(end, end.X * to),
        ])!.Select(transform.Apply)];
    }

    private static byte[] Obj(IReadOnlyList<Polygon> faces)
    {
        var text = new StringBuilder("o ramp\n");
        var next = 1;
        foreach (var face in faces)
        {
            foreach (var v in face.Vertices) text.Append(CultureInfo.InvariantCulture, $"v {v.X} {v.Y} {v.Z}\n");
            text.Append('f');
            foreach (var _ in face.Vertices) text.Append(' ').Append(next++);
            text.Append('\n');
        }
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static string Text(Vec3 v) => string.Create(CultureInfo.InvariantCulture, $"{v.X},{v.Y},{v.Z}");
}
