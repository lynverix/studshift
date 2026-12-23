using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class MapEditsTests
{
    [Fact]
    public void AGameplayPartIsListedAndEdited()
    {
        var root = new RobloxInstance("Model", "m");
        var part = new RobloxPart(PartKind.Block, new Vec3(1, 1, 1), new Vec3(2, 0, 0), new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
        root.Children.Add(new RobloxInstance("Part", "Booster") { Part = part, Velocity = new Vec3(0, 100, 0) });
        root.Children.Add(new RobloxInstance("Part", "Surf") { Part = part });

        var found = Assert.Single(MapEdits.Apply(root, 0.5, new Edits()));
        Assert.Equal("Booster@4,0,0", found.Key);
        MapEdits.Apply(root, 0.5, new Edits(new() { [found.Key] = new PartEdit("Accelerator", Velocity: [0, 150, 0]) }));
        Assert.Equal("Accelerator", root.Children[0].Name);
        Assert.Equal(150, root.Children[0].Velocity!.Value.Y);
        Assert.Equal(1, root.Children[0].Part!.Size.X);
    }
}
