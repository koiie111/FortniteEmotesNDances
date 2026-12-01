using FortniteEmotes.API;
using Xunit;

namespace FortniteEmotes;

public class CatalogSearchTests
{
    [Fact]
    public void ExactLookupAcceptsCatalogAndTranslatedNamesAndPrefersCatalogIdentity()
    {
        var other = new Emote { Name = "AnotherDance", IsEmote = false };
        var dance = new Emote { Name = "DanceMoves", IsEmote = false };
        var emote = new Emote { Name = "DanceMoves" };
        List<Emote> catalog = [other, emote, dance];
        string Translate(string name) => name == "AnotherDance" ? "DanceMoves" : "Dance Moves";

        Assert.Same(dance, CatalogSearch.FindExact(catalog, "DanceMoves", false, Translate));
        Assert.Same(dance, CatalogSearch.FindExact(catalog, "Dance Moves", false, Translate));
        Assert.Same(emote, CatalogSearch.FindExact(catalog, "DanceMoves", true, Translate));
        Assert.Null(CatalogSearch.FindExact(catalog, "Moves", false, Translate));
    }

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
