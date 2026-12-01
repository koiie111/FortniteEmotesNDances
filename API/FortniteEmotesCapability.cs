using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;

namespace FortniteEmotes.API;

// CounterStrikeSharp keeps the first registered supplier. Keep its target and the
// consumer-facing object in the shared assembly so both survive provider reloads.
public sealed class FortniteEmotesCapability : IFortniteEmotesAPI
{
    private static readonly FortniteEmotesCapability Shared = new();
    private static bool _registered;
    private IFortniteEmotesAPI? _provider;

    private FortniteEmotesCapability() { }

    public static void Attach(PluginCapability<IFortniteEmotesAPI> capability, IFortniteEmotesAPI provider)
    {
        if (!_registered)
        {
            Capabilities.RegisterPluginCapability(capability, () => Shared._provider == null ? null! : Shared);
            _registered = true;
        }

        if (Shared._provider != null)
            Detach(Shared._provider);
        Shared._provider = provider;
        provider.OnPlayerEmotePre += Shared.NotifyConsumers;
    }

    public static void Detach(IFortniteEmotesAPI provider)
    {
        if (!ReferenceEquals(Shared._provider, provider))
            return;

        provider.OnPlayerEmotePre -= Shared.NotifyConsumers;
        Shared._provider = null;
    }

    public event IFortniteEmotesAPI.OnPlayerEmoteFunc? OnPlayerEmotePre;

    private HookResult NotifyConsumers(CCSPlayerController player, Emote emote) =>
        InvokePreHandlers(OnPlayerEmotePre, player, emote);

    public static HookResult InvokePreHandlers(IFortniteEmotesAPI.OnPlayerEmoteFunc? handlers, CCSPlayerController player, Emote emote)
    {
        var strongest = HookResult.Continue;
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
        {
            var result = handler(player, emote);
            if (result == HookResult.Stop)
                return HookResult.Stop;
            if (result > strongest)
                strongest = result;
        }
        return strongest;
    }

    public bool PlayEmote(CCSPlayerController player, string name, ref string error)
    {
        if (_provider != null) return _provider.PlayEmote(player, name, ref error);
        error = "Fortnite Emotes is unloaded.";
        return false;
    }

    public bool PlayDance(CCSPlayerController player, string name, ref string error)
    {
        if (_provider != null) return _provider.PlayDance(player, name, ref error);
        error = "Fortnite Emotes is unloaded.";
        return false;
    }

    public void StopEmote(CCSPlayerController player) => _provider?.StopEmote(player);
    public bool IsDancing(CCSPlayerController player) => _provider?.IsDancing(player) == true;
    public bool IsReadyForDancing(CCSPlayerController player) => _provider?.IsReadyForDancing(player) == true;
    public List<Emote> GetDanceList() => _provider?.GetDanceList() ?? [];
    public List<Emote> GetEmoteList() => _provider?.GetEmoteList() ?? [];
}
