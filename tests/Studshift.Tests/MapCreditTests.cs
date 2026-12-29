using Studshift.Core.Roblox;

namespace Studshift.Tests;

public class MapCreditTests
{
    [Fact]
    public void KsfPagesNameTheirMappers()
    {
        // As it sits in the page: JSON inside a script string.
        const string page = """\"children\":[\"made by\",\" \",[[\"$\",\"$Lb\",\"mapper-204\",{\"href\":\"/players/STEAM_0:1:4\",\"prefetch\":false,\"children\":\"not_a_zombie\"}]],[[\"$\",\"$Lb\",\"mapper-7\",{\"href\":\"/players/x\",\"children\":\"Spy Complex\"}]]]""";
        Assert.Equal("not_a_zombie & Spy Complex", MapCredits.FromKsf(page));
        Assert.Null(MapCredits.FromKsf("<html>nothing found</html>"));
    }

    [Fact]
    public void MomentumAuthorsAreReadForTheExactMapOnly()
    {
        const string reply = """{"data":[{"name":"surf_me_too","credits":[{"type":0,"user":{"alias":"other"}}]},{"name":"surf_me","credits":[{"type":1,"user":{"alias":"helper"}},{"type":0,"user":{"alias":"maker "}}]}]}""";
        Assert.Equal("maker", MapCredits.FromMomentum(reply, "surf_me"));
        Assert.Null(MapCredits.FromMomentum(reply, "surf_none"));
    }

    [Theory]
    [InlineData("surf_me", "Me")]
    [InlineData("surf_shodan", "Shodan")]
    [InlineData("surf_aircontrol_ksf", "Aircontrol")]
    [InlineData("surf_sky_city", "Sky City")]
    public void TitlesAreWrittenAsStrafesNetDoes(string map, string title) => Assert.Equal(title, MapCredits.DisplayName(map));

    [Fact]
    public void SeveralCreatorsAreJoined()
    {
        Assert.Equal("a", MapCredits.Join(["a"]));
        Assert.Equal("a & b", MapCredits.Join(["a", "b"]));
        Assert.Equal("a, b, & c", MapCredits.Join(["a", "b", "c"]));
    }
}
