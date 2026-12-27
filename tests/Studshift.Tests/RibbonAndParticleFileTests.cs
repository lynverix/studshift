using System.Text;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Geometry;
using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class RibbonAndParticleFileTests
{
    private static MapEntity Entity(params (string Key, string Value)[] properties) =>
        new([.. properties.Select(p => KeyValuePair.Create(p.Key, p.Value))]);

    [Fact]
    public void ARopeRunsToItsNextKeyAndOneWithoutAKeyIsOnlyAnEnd()
    {
        using var assets = new AssetFileSystem();
        var ropes = RibbonExport.Ropes([
            Entity(("classname", "move_rope"), ("origin", "0 0 0"), ("NextKey", "End"), ("Width", "40"), ("Slack", "25"), ("TextureScale", "1"), ("RopeMaterial", "Chain.vmt")),
            Entity(("classname", "keyframe_rope"), ("origin", "0 0 320"), ("targetname", "end")),
            Entity(("classname", "move_rope"), ("origin", "0 0 0"), ("NextKey", "gone"))], assets);

        // Two strips, each with a back because the material is not known to be two-sided.
        Assert.Equal(4, ropes.Count);
        Assert.All(ropes, r => Assert.Equal("Chain", r.Material));
        Assert.Equal((0.0, 320.0), (ropes.Min(r => r.Vertices.Min(v => v.Z)), ropes.Max(r => r.Vertices.Max(v => v.Z))));
        Assert.Equal(40, ropes[0].Vertices.Max(v => v.X) - ropes[0].Vertices.Min(v => v.X), 6);
        Assert.Equal(0, ropes[0].Normal.Dot(ropes[2].Normal), 6);
        // Four pixels to a unit over 320 + 25 - 100 units of a 64 pixel picture.
        Assert.Equal(4 * 245 / 64.0, ropes[0].Uvs.Max(t => t.V) - ropes[0].Uvs.Min(t => t.V), 6);
    }

    [Fact]
    public void ATurnedTwoSidedMaterialRunsAlongTheRope()
    {
        using var folder = new TempDir();
        folder.Write("materials/chain.vmt", "UnlitGeneric { \"$nocull\" \"1\" \"$basetexturetransform\" \"center 0.5 0.5 scale 1 1 rotate 90 translate 0 0\" }");
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, [folder.Root]);

        var ropes = RibbonExport.Ropes([
            Entity(("classname", "move_rope"), ("origin", "0 0 0"), ("NextKey", "end"), ("Slack", "100"), ("TextureScale", "1"), ("RopeMaterial", "chain")),
            Entity(("classname", "info_target"), ("origin", "160 0 0"), ("targetname", "end"))], assets);

        Assert.Equal(2, ropes.Count);
        Assert.Equal(10, ropes[0].Uvs.Max(t => t.U) - ropes[0].Uvs.Min(t => t.U), 6);
        Assert.Equal(1, ropes[0].Uvs.Max(t => t.V) - ropes[0].Uvs.Min(t => t.V), 6);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(90, 0)]
    public void ARopeWithNothingToSpareIsStraight(double length, int extra) =>
        Assert.Equal(2 + extra, RibbonExport.Hang(new Vec3(0, 0, 0), new Vec3(100, 0, 0), length).Count);

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void ALooseRopeHangsAndKeepsItsLength(double rise)
    {
        var points = RibbonExport.Hang(new Vec3(0, 0, 0), new Vec3(100, 0, rise), 125);

        Assert.Equal((new Vec3(0, 0, 0), new Vec3(100, 0, rise)), (points[0], points[^1]));
        Assert.True(points[points.Count / 2].Z < rise / 2 - 10);
        Assert.InRange(points.Zip(points.Skip(1), (a, b) => (b - a).Length).Sum(), 120, 130);
    }

    [Fact]
    public void OnlySpotlightsThatStartOnHaveABeamInTheirColour()
    {
        var beams = RibbonExport.Spotlights([
            Entity(("classname", "point_spotlight"), ("origin", "0 0 0"), ("angles", "90 0 0"), ("spawnflags", "3"), ("SpotlightLength", "200"), ("SpotlightWidth", "50"), ("rendercolor", "255 0 0")),
            Entity(("classname", "point_spotlight"), ("origin", "0 0 0"), ("angles", "0 0 0"), ("spawnflags", "2"))]);

        Assert.Equal(4, beams.Count);
        Assert.Equal(-200, beams.Min(b => b.Vertices.Min(v => v.Z)), 6);
        Assert.All(beams, b => Assert.Equal(new Paint(1, 0, 0, 0.25), b.Paint));
    }

    [Fact]
    public void ALightCellIsSplitAlongTheShadowEdge()
    {
        double[] light = [1, 0, 0, 0];
        Assert.Equal([1, 2, 3, 0], BakedLight.AlongShadow([0, 1, 2, 3], i => new Vec3(light[i], 0, 0)));
        light = [0, 1, 0, 0];
        Assert.Equal([0, 1, 2, 3], BakedLight.AlongShadow([0, 1, 2, 3], i => new Vec3(light[i], 0, 0)));
        Assert.Equal([0, 1, 2], BakedLight.AlongShadow([0, 1, 2], _ => default));
    }

    /// <summary>A version 2 particle file: "parent" adds light and rises, and starts "child", which only bursts.</summary>
    private static byte[] ParticleFile()
    {
        var names = new List<string>();
        var body = new MemoryStream();
        var w = new BinaryWriter(body);
        void Name(string s) { if (!names.Contains(s)) names.Add(s); w.Write((ushort)names.IndexOf(s)); }
        void Text(string s) { w.Write(Encoding.UTF8.GetBytes(s)); w.Write((byte)0); }
        void Float(string key, float v) { Name(key); w.Write((byte)3); w.Write(v); }
        void Vector(string key, float x, float y, float z) { Name(key); w.Write((byte)12); w.Write(x); w.Write(y); w.Write(z); }
        void List(string key, params int[] items) { Name(key); w.Write((byte)15); w.Write(items.Length); foreach (var i in items) w.Write(i); }

        (string Type, string Name)[] elements = [("DmeParticleSystemDefinition", "parent"), ("DmeParticleSystemDefinition", "child"), ("DmeParticleChild", "child"),
            ("DmeParticleOperator", "emit_continuously"), ("DmeParticleOperator", "emit_instantaneously"), ("DmeParticleOperator", "Position Within Sphere Random"),
            ("DmeParticleOperator", "Color Random")];
        w.Write(elements.Length);
        foreach (var (type, name) in elements) { Name(type); Text(name); w.Write(new byte[16]); }

        w.Write(6);
        List("children", 2); List("emitters", 3); List("initializers", 5, 6); Float("radius", 8);
        Name("material"); w.Write((byte)5); Text("particle\\glow.vmt");
        Name("max_particles"); w.Write((byte)2); w.Write(10);
        w.Write(1); List("emitters", 4);
        w.Write(1); Name("child"); w.Write((byte)1); w.Write(1);
        w.Write(1); Float("emission_rate", 30);
        w.Write(0);
        w.Write(2); Vector("speed_in_local_coordinate_system_min", 0, 0, 32); Vector("speed_in_local_coordinate_system_max", 0, 0, 64);
        w.Write(2);
        foreach (var (key, red) in new[] { ("color1", 100), ("color2", 200) }) { Name(key); w.Write((byte)8); w.Write(new byte[] { (byte)red, 0, 0, 255 }); }

        var file = new MemoryStream();
        var f = new BinaryWriter(file);
        f.Write("<!-- dmx encoding binary 2 format pcf 1 -->\n\0"u8);
        f.Write((ushort)names.Count);
        foreach (var name in names) { f.Write(Encoding.UTF8.GetBytes(name)); f.Write((byte)0); }
        f.Write(body.ToArray());
        return file.ToArray();
    }

    [Fact]
    public void AParticleSystemFollowsItsFile()
    {
        using var folder = new TempDir();
        folder.Write("particles/test.pcf", ParticleFile());
        folder.Write("particles/broken.pcf", ParticleFile()[..300]);
        folder.Write("materials/particle/glow.vmt", "SpriteCard { $additive 1 }");
        using var assets = AssetFileSystem.ForCounterStrikeSource(null, [folder.Root]);
        var files = new ParticleFiles(assets);

        var emitter = Assert.Single(files.Find("PARENT"));
        Assert.Equal(new Vec3(0, 0, 1), emitter.Aim);
        Assert.Equal(("halo", (byte)150, 10.0, 16.0), (emitter.Particles.Style, emitter.Particles.Color.R, emitter.Particles.Rate, emitter.Particles.StartSize));
        Assert.Equal((32.0, 64.0), (emitter.Particles.SpeedMin, emitter.Particles.SpeedMax));
        Assert.Empty(files.Find("child"));
        Assert.Empty(files.Find("other"));

        var map = new MapModel { Name = "m" };
        map.Entities.AddRange([Entity(("classname", "info_particle_system"), ("origin", "0 0 0"), ("effect_name", "parent")),
            Entity(("classname", "info_particle_system"), ("origin", "0 0 0"), ("effect_name", "big_fountain"))]);
        var made = ParticleExport.Export(map, new CoordinateTransform(1.0 / 16), files.Find).Folder!.Children;
        Assert.Equal(["halo", "fountain"], made.Select(c => c.Children[0].Particles!.Style));
        Assert.Equal((1.0, 4.0), (made[0].Children[0].Particles!.StartSize, made[0].Children[0].Particles!.SpeedMax));
        // An aimed emitter leaves the part's front face, which looks along -Z.
        Assert.Equal(5u, ParticleExport.Properties(made[0].Children[0].Particles!)["EmissionDirection"]);
        Assert.Equal(-1, made[0].Part!.Z.Y, 6);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(200)]
    [InlineData(400)]
    public void ACutOffParticleFileIsRefused(int length) =>
        Assert.Throws<InvalidDataException>(() => Pcf.Parse(ParticleFile()[..length]));
}
