using FortniteEmotes.API;

namespace FortniteEmotes;

internal static class CatalogSearch
{
    internal static Emote? FindByToken(List<Emote> catalog, string name, bool isEmote, Func<string, string> translate)
    {
        string token = name.ToLower();
        foreach (var entry in catalog)
        {
            if (entry.IsEmote == isEmote &&
                (ContainsToken(entry.Name.ToLower(), '_', token) ||
                 ContainsToken(translate(entry.Name).ToLower(), ' ', token)))
                return entry;
        }

        return null;
    }

    private static bool ContainsToken(ReadOnlySpan<char> value, char separator, ReadOnlySpan<char> token)
    {
        foreach (var range in value.Split(separator))
        {
            if (value[range].SequenceEqual(token))
                return true;
        }

        return false;
    }
}
