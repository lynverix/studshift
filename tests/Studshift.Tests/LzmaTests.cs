using System.IO.Compression;
using System.Text;
using Studshift.Core.Formats;

namespace Studshift.Tests;

public class LzmaTests
{
    private static readonly byte[] Plain = Convert.FromBase64String("bm92YXJhbXBzdGFnZSBzdXJmc3VyZgAAgD9zdXJmbm92YQAAgD9zdXJmAACAP3JhbXBzdXJmc3VyZnN0YWdlc3RhZ2VzdXJmcmFtcHN1cmYAAIA/c3RhZ2VzdXJmAACAP3N1cmZyYW1wICAAAIA/c3VyZgAAgD8AAIA/c3RhZ2VzdXJmcmFtcHN1cmYAAIA/cmFtcG5vdmFzdGFnZXJhbXAAAIA/c3VyZgAAgD9ub3ZhAACAPyByYW1wc3VyZgAAgD8AAIA/IHJhbXBub3Zhc3VyZgAAgD8gc3VyZgAAgD9zdXJmAACAP3JhbXBzdGFnZSAAAIA/c3RhZ2Vub3Zhc3RhZ2UAAIA/c3RhZ2Vub3Zhbm92YXJhbXByYW1wIHJhbXBzdXJmAACAP25vdmEAAIA/c3RhZ2Vub3ZhIHN0YWdlbm92YQAAgD9zdXJmc3VyZgAAgD9zdGFnZXJhbXBub3ZhcmFtcHN0YWdlc3RhZ2VzdXJmIHN1cmYAAIA/AACAP25vdmFub3ZhIG5vdmEAAIA/c3RhZ2UAAIA/c3RhZ2VzdXJmc3VyZm5vdmFzdGFnZSAgc3VyZnN1cmYgIG5vdmEgAACAPyBzdGFnZW5vdmEgc3RhZ2Ugbm92YXN1cmZzdGFnZW5vdmFyYW1wAACAP3N1cmZzdGFnZXN1cmZyYW1wbm92YXJhbXAgcmFtcHN0YWdlc3RhZ2VzdGFnZXN1cmZyYW1wc3RhZ2VzdGFnZQAAgD9ub3ZhcmFtcHN0YWdlAACAP25vdmEgc3RhZ2Vub3ZhIHN0YWdlcmFtcHJhbXBzdXJmcmFtcHJhbXByYW1wIHJhbXBzdXJmc3RhZ2UAAIA/cmFtcG5vdmFub3Zhc3VyZnJhbXBzdGFnZQAAgD9ub3ZhAACAPwAAgD9ub3ZhcmFtcCAAAIA/AACAPyAgIHN1cmZzdGFnZSAAAIA/c3RhZ2VzdGFnZXN0YWdlc3RhZ2VzdXJmc3RhZ2Ugc3RhZ2VzdXJmcmFtcHN1cmZyYW1wc3RhZ2VyYW1wc3VyZm5vdmEAAIA/c3VyZnN1cmZzdXJmAACAP3JhbXAAAIA/c3VyZm5vdmEAAIA/c3VyZnN1cmZyYW1wAACAP3N0YWdlcmFtcCBub3Zhbm92YQAAgD9ub3Zhc3RhZ2VzdXJmc3VyZnN0YWdlc3RhZ2VzdGFnZXN0YWdlbm92YXN1cmZyYW1wc3VyZiBub3ZhIG5vdmFzdGFnZSByYW1wAACAP3N1cmZyYW1wAACAP25vdmFyYW1wIAAAgD9zdXJmAACAP25vdmEgc3VyZiBub3ZhAACAP25vdmFyYW1wbm92YXJhbXAAAIA/AACAPwAAgD9ub3ZhIHJhbXAAAIA/cmFtcHJhbXBzdGFnZSByYW1wcmFtcAAAgD9zdGFnZW5vdmEgc3VyZnN1cmZub3Zhc3RhZ2Vub3ZhcmFtcCAAAIA/bm92YXN0YWdlIG5vdmFub3Zhc3VyZnJhbXBzdXJmcmFtcHN0YWdlcmFtcG5vdmFyYW1wc3RhZ2UAAIA/AACAP3N1cmZzdGFnZSBub3ZhIHN1cmYgc3VyZnN0YWdlIHJhbXBzdGFnZXJhbXBzdGFnZSBub3Zhc3VyZiBzdGFnZXN0YWdlc3RhZ2Ugc3VyZiByYW1wcmFtcHJhbXBzdXJmcmFtcAAAgD9zdGFnZSByYW1wAACAPwAAgD9zdGFnZSBub3ZhcmFtcAAAgD8AAIA/cmFtcHN1cmZzdXJmICBzdXJmAACAPyByYW1wc3RhZ2VyYW1wcmFtcHN1cmZub3ZhcmFtcG5vdmEAAIA/cmFtcAAAgD9ub3Zhbm92YQAAgD9zdGFnZXJhbXBzdXJmIG5vdmFzdGFnZSAAAIA/AACAP3N0YWdlAACAP3JhbXAAAIA/cmFtcAAAgD8AAIA/c3VyZnN0YWdlcmFtcAAAgD9zdXJmcmFtcHJhbXByYW1wc3RhZ2UAAIA/IHN1cmYAAIA/H6b3Nh1/YY0VMucOIOKmZo3n9H6EZ+VG1T7I4qEle9slbJs+T7tJgUbvcDDL+VNyUtzOrddktqMvuwmt6uEJxKmXIDl1NSuHixRcikLYhM9M/actjh1d2SWJCC2FKnEihz7oBa3ViUIWejhShhlcZ5+caZTkW4qxCYASBwlh833kNt39yZ1uda9lR8+xG0IHJILcUxwrw5B8lhfrXlCJ5AGGuqilfRGeb7ZdAKvDKvOOZn8CLoctScwVyQuZm3crT8em/UyRShZub3ZhcmFtcHN0YWdlIHN1cmZzdXJmAACAP3N1cmZub3ZhAACAP3N1cmYAAIA/cmFtcHN1cmZzdXJmc3RhZ2VzdGFnZXN1cmZyYW1wc3VyZgAAgD9zdGFnZXN1cmYAAIA/c3VyZnJhbXAgIAAAgD9zdXJmAACAPwAAgD9zdGFnZXN1cmZyYW1wc3VyZgAAgD9yYW1wbm92YXN0YWdlcmFtcAAAgD9zdXJmAACAP25vdmEAAIA/IHJhbXBzdXJmAACAPwAAgD8gcmFtcG5vdmFzdXJmAACAPyBzdXJmAACAP3N1cmYAAIA/cmFtcHN0YWdlIAAAgD9zdGFnZW5vdmFzdGFnZQAAgD9zdGFnZW5vdmFub3ZhcmFtcHJhbXAgcmFtcHN1cmYAAIA/bm92YQAAgD9zdGFnZW5vdmEgc3RhZ2Vub3ZhAACAP3N1cmZzdXJmAACAP3N0YWdlcmFtcG5vdmFyYW1wc3RhZ2VzdGFnZXN1cmYgc3VyZgAAgD8AAIA/bm92YW5vdmEgbm92YQAAgD9zdGFnZQAAgD9zdGFnZXN1cmZzdXJmbm92YXN0YWdlICBzdXJmc3VyZiAgbm92YSAAAIA/IHN0YWdlbm92YSBzdGFnZSBub3Zhc3VyZnN0YWdlbm92YXJhbXAAAIA/c3VyZg==");

    [Theory]
    [InlineData("XQAAAQAANxvLMpWbvdpOTilSSyYgdK4Y3wsQsgV/5sF+O1yOLYhSPZK99gnvFE5YVuiAUwvJvXAtlJH3dQIY5pSNUzQoVh0Gpej2tQjhCbt5BKe4qnEkAN1Pdmm++qQo8KVn2JCtjtHh8+IKdw8R9c/7vKat4xtAfzbRZWsNUKzcF3NnQjGyzemRJDkK3OhFMHFkKc/Cr6wm50TxO5aka44UpW/RQhGfMNfN53WJxsNADLetP56XwKXpAL41XQdoq+42H0iHnLOrZXKfToDEXwIJUtaBj6yXPGBmS39Shc7/IDua6Ak03ITqwC2shpJ6H4iI9IaeKtPSfmtvBevR0NMZF/Xw1B9gSusadKZ0q1MkgOuqW7oosXWMmyX+6c1vckCH3ytGga2v30PFrG+uBJl6xL5eXESrhk/id3VzmOTBcY1plAIfg4FpWP02cz98GGmVKwE/iyBGYt2PDRv66zHVURbRgFmtubcw9m5piUM4+R0L5rB6OqhaRnixw3dkQ6s4LlgX/mF75K8Izn7K06EYiYTZ9gNslqV6PZ/znKuQWj/IZYkvYlDmATgikE2/SPnc7QxlbovUpmdMqHCXPXQAKvHpz7UWmRSyHbcrwuQz2YiFOUgj/KYn4MtGBXMy1jqZK2ShD9+UInvsNNAON1ZkUS6Y92L5ac/R8hsF2g00wFcBZ+yhGx0wlYqi6pc8YtTyQ//+1+lS")]
    [InlineData("EgAAAQAANxyqLNI1qSRMBxsEL7byfSUKdUwfMpg7iUygDtVtyGgNFbXX9t7vZXGtcD1GSnOX313lA3oanbuHMEyUZbxAQMCIyQ2QQ/qQ8yMKjaffdYXt/gZPvY5HjpMxA5ZSQkyWqcKetL8yf21OJwfpdYBxOKuo2DqSIP8AXeR6B4lu2WzL4u78JZp+CM5SAhFt0+c9LOM+2o/05JFKkqAVr+oWNvpIaaS6ELwpDFKrUcnQd52DpyxsHPTsVEf0GXOMkiXV5L+7HHhpEYceXwey6RtISJXpvTPQYBwlTEJ2Yx/LVpbffTdqHGKa5d/t+c72Lb4xSIfh1rURrk3rtviHPKKPN1VuIKJ0TYTa/gj4elEKBA0igIGo2BGwksJA6KiweVJYuy02J6iwJsmfDYMCKG3mh9sPK1u6/1W8oGuF508T9/ygHW4ySMIl3TL/lsPi1baLsVkX7v5b9HErXXOfF/HnN+fWPCE/354YV4/98c9I2zRo2V2KjfC0xWw7MX7xYJEnLW2ubaFA+4qnPmP7LHeXqAI0kP4RFfXn/1rUhbGukMAU6u8LszN+sDwdoOmWC2wZbR/O/b3JVevDG34wa8NjF9aaytBH/eO4NqQlz9WSUZe1n8s9wlZjBrgPsdUMadVgk9o4S7AFOlF6t7flxJ+dvhNY5mqjvbChU2RDfSnMxbI9It//7Ay5jQ==")]
    public void DecompressesReferenceStreams(string compressed)
    {
        var data = Convert.FromBase64String(compressed);
        Assert.Equal(Plain, Lzma.Decompress(data.AsSpan(0, 5), data.AsSpan(5), Plain.Length));
        var valve = new byte[12 + data.Length];
        "LZMA"u8.CopyTo(valve);
        BitConverter.GetBytes(Plain.Length).CopyTo(valve, 4);
        BitConverter.GetBytes(data.Length - 5).CopyTo(valve, 8);
        data.CopyTo(valve, 12);
        Assert.Equal(Plain, Lzma.DecompressValve(valve));
        Assert.Throws<InvalidDataException>(() => Lzma.Decompress(data.AsSpan(0, 5), data.AsSpan(5, data.Length / 2), Plain.Length));
    }

    [Theory]
    [InlineData(CompressionLevel.NoCompression)]
    [InlineData(CompressionLevel.Optimal)]
    public void PakZipReadsStoredAndDeflatedEntries(CompressionLevel level)
    {
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = archive.CreateEntry("materials/a.vmt", level).Open())
            entry.Write(Plain);
        var pak = new PakZip(zip.ToArray());
        Assert.Equal(Plain, pak.Read(Assert.Single(pak.Entries)));
    }
}
