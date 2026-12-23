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

        var all = MapEdits.Apply(root, 0.5, new Edits());
        Assert.Equal(2, all.Count);
        var found = all[0];
        Assert.Equal("Booster@4,0,0", found.Key);
        MapEdits.Apply(root, 0.5, new Edits(new() { [found.Key] = new PartEdit("Accelerator", Velocity: [0, 150, 0]) }));
        Assert.Equal("Accelerator", root.Children[0].Name);
        Assert.Equal(150, root.Children[0].Velocity!.Value.Y);
        Assert.Equal(1, root.Children[0].Part!.Size.X);
    }

    [Fact]
    public void OneLightCanBeEditedOnItsOwn()
    {
        var part = new RobloxPart(PartKind.Block, new Vec3(1, 1, 1), new Vec3(2, 0, 0), new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
        var holder = new RobloxInstance("Part", "Light") { Part = part };
        holder.Children.Add(new RobloxInstance("PointLight", "Light") { Light = new RobloxLight((1, 2, 3), 2, 10) });
        var root = new RobloxInstance("Model", "m");
        root.Children.Add(holder);
        var key = MapEdits.Apply(root, 1, new Edits())[0].Key;

        MapEdits.Apply(root, 1, new Edits(new() { [key] = new PartEdit(Brightness: 3, Color: "#ff0080") }, LightRange: 2));

        var light = root.Children[0].Children[0].Light!;
        Assert.Equal((3.0, 20.0, ((byte)255, (byte)0, (byte)128)), (light.Brightness, light.Range, light.Color));
    }

    [Theory]
    [InlineData("LightmappedGeneric { $basetexture a }", 0)]
    [InlineData("LightmappedGeneric { $basetexture gone }", 1)]
    [InlineData("UnlitGeneric { $basetexture a $additive 1 }", 2)]
    public void OnlyUnusualMaterialsHaveNotes(string text, int notes) =>
        Assert.Equal(notes, Studshift.Core.Formats.Vmt.Parse(text).Notes(text, p => p == "materials/a.vtf").Count);

    [Fact]
    public void ALightKeepsItsColourInThePartList()
    {
        var part = new SpecialPart("k", "Light", [0, 0, 0], [1, 1, 1], null, false, [], new RobloxLight((200, 100, 50), 1, 10));
        var text = System.Text.Json.JsonSerializer.Serialize(part, MapEdits.Json);
        Assert.Equal(part.Light, System.Text.Json.JsonSerializer.Deserialize<SpecialPart>(text, MapEdits.Json)!.Light);
    }
}
