using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Studshift.Core.Assets;
using Studshift.Core.Formats;
using Studshift.Core.Imaging;

namespace Studshift.Tests;

public class FormatTests
{
    /// <summary>VTF 7.2 BGRA8888 where each image is filled with a value identifying mip, frame and face.</summary>
    public static byte[] Vtf72(int size, int frames, bool cubemap, int mips)
    {
        var faces = cubemap ? 6 : 1;
        var data = new MemoryStream();
        var w = new BinaryWriter(data);
        w.Write("VTF\0"u8);
        w.Write(7); w.Write(2); w.Write(80);
        w.Write((ushort)size); w.Write((ushort)size);
        w.Write(cubemap ? (uint)VtfFlags.EnvironmentMap : 0u);
        w.Write((ushort)frames); w.Write((ushort)0xFFFF);
        w.Write(new byte[4 + 12 + 4]);
        w.Write(1f);
        w.Write((int)VtfFormat.BGRA8888);
        w.Write((byte)mips);
        w.Write((int)VtfFormat.None);
        w.Write((byte)0); w.Write((byte)0);
        w.Write((ushort)1);
        w.Write(new byte[80 - (int)data.Length]);
        for (var mip = mips - 1; mip >= 0; mip--)
            for (var frame = 0; frame < frames; frame++)
                for (var face = 0; face < faces; face++)
                    for (var p = 0; p < Math.Max(size >> mip, 1) * Math.Max(size >> mip, 1); p++)
                        w.Write(new byte[] { (byte)mip, (byte)face, (byte)frame, 255 });
        return data.ToArray();
    }

    [Fact]
    public void VtfLayoutSelectsMipFrameAndFace()
    {
        var vtf = Vtf.Parse(Vtf72(8, 3, cubemap: true, mips: 3));
        Assert.Equal((3, 6, 3), (vtf.Frames, vtf.Faces, vtf.MipCount));
        for (var mip = 0; mip < 3; mip++)
            for (var frame = 0; frame < 3; frame++)
                for (var face = 0; face < 6; face++)
                    Assert.Equal(new byte[] { (byte)frame, (byte)face, (byte)mip, 255 }, vtf.DecodeRgba(frame, face, mip: mip)[..4]);
        Assert.Throws<InvalidDataException>(() => Vtf.Parse(Vtf72(8, 3, true, 3)[..^1]));
        Assert.Throws<InvalidDataException>(() => Vtf.Parse(new byte[100]));
    }

    [Theory]
    [InlineData(255)]
    [InlineData(40)]
    public void PngRoundTrips(byte alpha)
    {
        var rgba = Enumerable.Range(0, 5 * 3 * 4).Select(i => i % 4 == 3 ? alpha : (byte)(i * 11)).ToArray();
        var (w, h, decoded) = Images.ReadPng(Png.Encode(5, 3, rgba));
        Assert.Equal((5, 3), (w, h));
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void ExporterRecursesResolvesCollisionsSkipsAndReports()
    {
        using var temp = new TempDir();
        temp.Write("in/a.vtf", Vtf72(4, 2, false, 1));
        temp.Write("in/a_frame000.vtf", Vtf72(4, 1, false, 1));
        temp.Write("in/sub/a.vtf", Vtf72(4, 1, true, 1));
        temp.Write("in/bad.vtf", "junk");

        var options = new TextureExportOptions(Recursive: true);
        var first = TextureExporter.ExportDirectory(temp.At("in"), temp.At("out"), options);
        Assert.Equal("bad.vtf", Assert.Single(first, r => r.Error != null).Source);
        Assert.Equal(9, first.Sum(r => r.Outputs.Count));
        Assert.True(File.Exists(temp.At("out", "a_frame000.png")));
        Assert.True(File.Exists(temp.At("out", "a_frame000_2.png")));
        Assert.True(File.Exists(temp.At("out", "sub", "a_up.png")));

        var second = TextureExporter.ExportDirectory(temp.At("in"), temp.At("out"), options);
        Assert.Equal((0, 9, 1), (second.Sum(r => r.Outputs.Count), second.Sum(r => r.Skipped), second.Count(r => r.Error != null)));
        Assert.True(File.Exists(temp.At("out", "textures-2.json")));

        var flat = TextureExporter.ExportDirectory(temp.At("in"), temp.At("flat"), new TextureExportOptions());
        Assert.Equal(3, flat.Count);
    }

    [Fact]
    public void KeyValuesKeepsDuplicatesAndAppliesConditions()
    {
        var root = KeyValues.Parse("""
            // comment
            Block { key "a b" key c "path" "x\y" skip 1 [$X360] keep 1 [!$X360] }
            """).Child("block")!;
        Assert.Equal(["a b", "c"], root.All("KEY").Select(n => n.Value!));
        Assert.Equal(@"x\y", root.Get("path"));
        Assert.Null(root.Get("skip"));
        Assert.Equal("1", root.Get("keep"));
        Assert.Throws<InvalidDataException>(() => KeyValues.Parse("a {"));
        Assert.Throws<InvalidDataException>(() => KeyValues.Parse("}"));
    }

    [Fact]
    public void VmtAppliesPatchAndDx9Block()
    {
        var vmt = Vmt.Parse("patch { include \"materials/base.vmt\" replace { $translucent 1 } }",
            path => path == "materials/base.vmt"
                ? "LightmappedGeneric { $basetexture \"a\\b\" $envmap env_cubemap \">=dx90\" { $bumpmap n } }"
                : null);
        Assert.Equal("LightmappedGeneric", vmt.Shader);
        Assert.True(vmt.Translucent);
        Assert.Equal(["materials/a/b.vtf", "materials/n.vtf"], vmt.Textures().Select(t => t.Path));
        Assert.Throws<FileNotFoundException>(() => Vmt.Parse("patch { include x.vmt }", _ => null));
    }

    private static byte[] VpkWith(byte[] content, uint crc)
    {
        var tree = new MemoryStream();
        var w = new BinaryWriter(tree);
        void Text(string s) { w.Write(Encoding.UTF8.GetBytes(s)); w.Write((byte)0); }
        Text("txt"); Text("materials"); Text("a");
        w.Write(crc); w.Write((ushort)2); w.Write((ushort)0x7FFF); w.Write(0u); w.Write((uint)content.Length - 2);
        w.Write((ushort)0xFFFF); w.Write(content.AsSpan(0, 2));
        Text(""); Text(""); Text("");

        var file = new byte[12 + tree.Length + content.Length - 2];
        BinaryPrimitives.WriteUInt32LittleEndian(file, 0x55AA1234);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)tree.Length);
        tree.ToArray().CopyTo(file, 12);
        content.AsSpan(2).CopyTo(file.AsSpan(12 + (int)tree.Length));
        return file;
    }

    [Fact]
    public void VpkReadsPreloadAndDataAndChecksCrc()
    {
        using var temp = new TempDir();
        var content = "hello world"u8.ToArray();
        var good = Vpk.Open(temp.Write("g_dir.vpk", VpkWith(content, Crc32.Compute(content))));
        Assert.Equal(content, good.Read(good.Entries["MATERIALS/A.TXT"]));
        var bad = Vpk.Open(temp.Write("b_dir.vpk", VpkWith(content, 1)));
        Assert.Throws<InvalidDataException>(() => bad.Read(bad.Entries["materials/a.txt"]));
    }

    [Fact]
    public void FileSystemPrefersPakfileThenUserDirectoriesThenGame()
    {
        using var temp = new TempDir();
        temp.Write("game/cstrike/gameinfo.txt", "");
        temp.Write("game/cstrike/materials/x.vmt", "game");
        temp.Write("game/cstrike/materials/y.vmt", "game");
        temp.Write("game/cstrike/custom/mod/materials/y.vmt", "custom");
        temp.Write("extra/materials/x.vmt", "extra");
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = archive.CreateEntry("materials/z.vmt").Open())
            entry.Write("pak"u8);

        using var fs = AssetFileSystem.ForCounterStrikeSource(temp.At("game"), [temp.At("extra")], zip.ToArray());
        string Read(string path) => Encoding.UTF8.GetString(fs.TryRead(path)!.Data);
        Assert.Equal("extra", Read(@"Materials\X.vmt"));
        Assert.Equal("custom", Read("materials/y.vmt"));
        Assert.Equal("pak", Read("materials/z.vmt"));
        Assert.Equal("bsp pakfile", fs.TryRead("materials/z.vmt")!.Source);
        Assert.Null(fs.TryRead("materials/missing.vmt"));
    }

    [Fact]
    public void GameLocatorReadsLibrariesAndAcceptsCstrikeFolder()
    {
        using var temp = new TempDir();
        temp.Write("steam/steamapps/libraryfolders.vdf", "libraryfolders { 0 { path \"D:\\\\Games\" } }");
        Assert.Contains(@"D:\Games", GameLocator.Libraries(temp.At("steam")));
        temp.Write("css/cstrike/gameinfo.txt", "");
        Assert.Equal(temp.At("css"), GameLocator.Resolve(temp.At("css", "cstrike")));
        Assert.Throws<DirectoryNotFoundException>(() => GameLocator.Resolve(temp.At("steam")));
    }
}
