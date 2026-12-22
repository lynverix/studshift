using Studshift.Core.Formats;
using Xunit.Abstractions;

namespace Studshift.Tests;

/// <summary>Checks a user-supplied, authorized map that is never committed. Set STUDSHIFT_SURF_BSP.</summary>
public sealed class SurfMapFactAttribute : FactAttribute
{
    public static readonly string? Map = Environment.GetEnvironmentVariable("STUDSHIFT_SURF_BSP");
    public SurfMapFactAttribute() { if (!File.Exists(Map)) Skip = "STUDSHIFT_SURF_BSP is not set."; }
}

public class SurfMapTests(ITestOutputHelper log)
{
    [SurfMapFact]
    public void SurfMapAndEveryPakfileEntryRead()
    {
        var bsp = Bsp.Parse(File.ReadAllBytes(SurfMapFactAttribute.Map!));
        Assert.NotEmpty(bsp.ToMapModel("surf").Brushes);
        var pak = new PakZip(bsp.Pakfile);
        foreach (var entry in pak.Entries) pak.Read(entry); // verifies each CRC
        log.WriteLine($"{pak.Entries.Count} pakfile entries, {pak.Entries.Count(e => e.Method == 14)} LZMA");
    }
}
