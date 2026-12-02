namespace FortniteEmotes;

// Each menu or selection reads one snapshot at one instant.
internal readonly record struct PurchasedModels(IReadOnlyDictionary<string, ulong> Expirations, ulong Now)
{
    internal bool Contains(string model) =>
        Expirations.TryGetValue(model, out ulong expires) && (expires == 0 || Now < expires);
}
