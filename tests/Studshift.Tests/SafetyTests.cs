using System.Security.Cryptography;
using Studshift.Core.Assets;
using Studshift.Core.Tools;

namespace Studshift.Tests;

public class SafetyTests
{
    private static readonly byte[] One = [1], Two = [2];

    [Fact]
    public void RefusesForeignNonEmptyDirectory()
    {
        using var temp = new TempDir();
        var snapshot = temp.Write("maps/stage1.vmf", "mine");
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("maps"), overwrite: true));
        Assert.Equal("mine", File.ReadAllText(snapshot));
        Assert.False(File.Exists(temp.At("maps", OutputDirectory.Marker)));
    }

    [Fact]
    public void RefusesDirectoryContainingAnInput()
    {
        using var temp = new TempDir();
        var input = temp.Write("work/a.bsp", One);
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("work"), inputs: input));
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.Root, inputs: input));
    }

    [Fact]
    public void OverwritesOnlyOwnFilesAndOnlyWhenAsked()
    {
        using var temp = new TempDir();
        OutputDirectory.Open(temp.At("out")).Write("a.txt", One);
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("out")).Write("a.txt", Two));
        OutputDirectory.Open(temp.At("out"), overwrite: true).Write("a.txt", Two);
        Assert.Equal(Two, File.ReadAllBytes(temp.At("out", "a.txt")));

        temp.Write("out/user.txt", One);
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("out"), overwrite: true).Write("user.txt", Two));
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("out"), overwrite: true).Write("../escape.txt", Two));
    }

    [Fact]
    public void NeverOverwritesVmfAndRefusesForeignSnapshots()
    {
        using var temp = new TempDir();
        OutputDirectory.Open(temp.At("out")).Write("own.vmf", One);
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("out"), overwrite: true).Write("own.vmf", Two));
        temp.Write("out/sub/snapshot.vmf", One);
        Assert.Throws<IOException>(() => OutputDirectory.Open(temp.At("out"), overwrite: true));
    }

    [BspSourceFact]
    public async Task DecompileRefusesExistingFilesAndLeavesBspUntouched()
    {
        using var temp = new TempDir();
        var bsp = temp.Write("in/map.bsp", File.ReadAllBytes(Env.Map("test_speakers")));
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(bsp)));
        var vmf = temp.Write("in/map.vmf", "hand made snapshot");

        await Assert.ThrowsAsync<IOException>(() => BspSource.Locate().DecompileAsync(bsp, vmf));
        Assert.Equal("hand made snapshot", File.ReadAllText(vmf));
        await BspSource.Locate().DecompileAsync(bsp, temp.At("fresh", "map.vmf"));
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(bsp))));
    }

    [BspSourceFact]
    public void CliConvertTwiceNeedsOverwriteAndKeepsBothVmfs()
    {
        using var temp = new TempDir();
        var bsp = temp.Write("in/map.bsp", File.ReadAllBytes(Env.Map("test_speakers")));
        string[] args = ["convert", bsp, "--output", temp.At("out")];
        var first = Env.Cli(args);
        Assert.True(first.Code == 0, first.Output);
        Assert.Equal(1, Env.Cli(args).Code);
        var third = Env.Cli([.. args, "--overwrite"]);
        Assert.True(third.Code == 0, third.Output);
        Assert.Equal(2, Directory.GetFiles(temp.At("out"), "map.vmf", SearchOption.AllDirectories).Length);
    }
}
