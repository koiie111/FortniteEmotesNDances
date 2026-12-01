using FortniteEmotes.API;
using Xunit;

namespace FortniteEmotes;

public class CatalogSearchTests
{
    [Theory]
    [InlineData("wave")]
    [InlineData("ПРИВЕТ")]
    [InlineData("emote")]
    public void FirstWholeTokenMatchWins(string token)
    {
        var first = new Emote { Name = "Emote_Wave" };
        var second = new Emote { Name = "Emote_Wave_02" };
        var dance = new Emote { Name = "Dance_Wave", IsEmote = false };
        Assert.Same(first, CatalogSearch.FindByToken([dance, first, second], token, true, _ => "Привет другу"));
    }

    [Theory]
    [InlineData("wav")]
    [InlineData("wave_extra")]
    [InlineData("Прив")]
    public void SearchRequiresOneFullToken(string token)
    {
        Assert.Null(CatalogSearch.FindByToken([new Emote { Name = "Emote_Wave" }], token, true, _ => "Привет другу"));
    }

    [Fact]
    public void ObservesNameChangesThroughThePublicCatalogObjects()
    {
        var entry = new Emote { Name = "Emote_Before" };
        entry.Name = "Emote_After";
        Assert.Null(CatalogSearch.FindByToken([entry], "before", true, name => name));
        Assert.Same(entry, CatalogSearch.FindByToken([entry], "after", true, name => name));
    }
}
