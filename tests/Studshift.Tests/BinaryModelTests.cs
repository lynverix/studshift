using System.Text;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class BinaryModelTests
{
    [Fact]
    public void WritesClassesPropertiesAndParents()
    {
        var part = new RobloxPart(PartKind.Block, new Vec3(4, 5, 6), new Vec3(-1.5, 2, 3), new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
        var root = new RobloxInstance("Model", "m");
        var folder = new RobloxInstance("Folder", "f");
        folder.Children.Add(new RobloxInstance("Part", "a") { Part = part, Color = (1, 2, 3) });
        folder.Children.Add(new RobloxInstance("Part", "Booster") { Part = part, Velocity = new Vec3(0, 125, 0), Color = (4, 5, 6) });
        root.Children.Add(folder);
        var stream = new MemoryStream();
        RobloxBinaryWriter.Write(stream, root);

        var reader = new BinaryReader(new MemoryStream(stream.ToArray()));
        Assert.Equal("<roblox!", Encoding.ASCII.GetString(reader.ReadBytes(8)));
        reader.ReadBytes(8);
        Assert.Equal(3, reader.ReadInt32());
        Assert.Equal(4, reader.ReadInt32());
        reader.ReadBytes(8);
        var chunks = new List<(string Name, byte[] Data)>();
        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var name = Encoding.ASCII.GetString(reader.ReadBytes(4)).TrimEnd('\0');
            Assert.Equal(0, reader.ReadInt32());
            var length = reader.ReadInt32();
            reader.ReadInt32();
            chunks.Add((name, reader.ReadBytes(length)));
        }
        Assert.Equal("END", chunks[^1].Name);

        // Part is the third class seen: Model, Folder, Part.
        byte[] Values(string property) => chunks.Where(c => c.Name == "PROP").Select(c =>
        {
            var data = new BinaryReader(new MemoryStream(c.Data));
            var id = data.ReadInt32();
            var name = Encoding.UTF8.GetString(data.ReadBytes(data.ReadInt32()));
            data.ReadByte();
            return (id, name, rest: data.ReadBytes(c.Data.Length));
        }).Single(p => p.id == 2 && p.name == property).rest;

        Assert.Equal([1, 4, 2, 5, 3, 6], Values("Color3uint8"));
        // Vectors are X of both, then Y of both, then Z, each block interleaved as Roblox floats.
        var velocity = Values("Velocity");
        Assert.Equal(24, velocity.Length);
        Assert.Equal(uint.RotateLeft(BitConverter.SingleToUInt32Bits(125f), 1),
            (uint)(velocity[9] << 24 | velocity[11] << 16 | velocity[13] << 8 | velocity[15]));

        // Children are listed before parents (referents 2, 3, 1, 0 with parents 1, 1, 0, -1), as zigzag deltas.
        var parents = chunks.Single(c => c.Name == "PRNT").Data;
        Assert.Equal(37, parents.Length);
        Assert.Equal([4, 2, 3, 1], parents[17..21]);
        Assert.Equal([2, 0, 1, 1], parents[33..37]);
    }

    [Fact]
    public void APlaceHoldsTheModelInTheWorkspaceService()
    {
        using var stream = new MemoryStream();
        RobloxBinaryWriter.WritePlace(stream, new RobloxInstance("Model", "m"));
        var bytes = stream.ToArray();

        var at = bytes.AsSpan().IndexOf("Workspace"u8);
        // Service flag, one instance, its referent, its marker.
        Assert.Equal(1, bytes[at + 9]);
        Assert.Equal(1, BitConverter.ToInt32(bytes, at + 10));
        Assert.Equal(1, bytes[at + 18]);
    }

    [Fact]
    public void ThePluginOnlyActsOnItsOwnMap()
    {
        var text = System.Text.Encoding.UTF8.GetString(MapUpload.Plugin("surf_x", "print('ran')"));

        Assert.Contains("workspace:FindFirstChild(\"surf_x\")", System.Net.WebUtility.HtmlDecode(text));
        Assert.Contains("IsRunning", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheStudioScriptSetsLightingThenSavesLightingScript(bool baked)
    {
        var plan = new UploadPlan([], []) { Textures = new Dictionary<string, UploadItem>(), Baked = baked };
        var script = MapUpload.Script("surf_x", plan, new Dictionary<string, long>());

        var run = script.IndexOf("do -- run LightingScript", StringComparison.Ordinal);
        var bake = script.IndexOf("do -- baked lighting", StringComparison.Ordinal);
        var save = script.IndexOf("do -- save LightingScript", StringComparison.Ordinal);
        Assert.True(run > 0 && save > run);
        Assert.Equal(baked, bake > run && bake < save);
    }

    [Fact]
    public void APlaceCanCarryTheMapsLighting()
    {
        var lighting = new RobloxLighting((255, 200, 100), (70, 70, 70), 2, 7.5, 40, (1, 2, 3), 0, 1000);
        using var stream = new MemoryStream();
        RobloxBinaryWriter.WritePlace(stream, new RobloxInstance("Model", "m"), lighting);
        var bytes = stream.ToArray();

        Assert.True(bytes.AsSpan().IndexOf("TimeOfDay"u8) > 0);
        Assert.True(bytes.AsSpan().IndexOf("07:30:00"u8) > 0);
    }
}
