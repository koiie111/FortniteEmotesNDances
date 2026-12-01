using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using FortniteEmotes.API;
using Xunit;

namespace FortniteEmotes.Tests;

public class CapabilityReloadTests
{
    [Theory]
    [InlineData(HookResult.Handled, 2)]
    [InlineData(HookResult.Stop, 0)]
    public void CachedConsumerAndSubscriptionFollowReplacementProvider(HookResult veto, int expectedObservations)
    {
        var capability = new PluginCapability<IFortniteEmotesAPI>("FortniteEmotes");
        var first = new Provider("first");
        var second = new Provider("second");
        FortniteEmotesCapability.Attach(capability, first);
        var cached = Assert.IsAssignableFrom<IFortniteEmotesAPI>(capability.Get());
        int observations = 0;
        HookResult Veto(CCSPlayerController player, Emote emote) => veto;
        HookResult Observe(CCSPlayerController player, Emote emote)
        {
            observations++;
            return HookResult.Continue;
        }
        cached.OnPlayerEmotePre += Veto;
        cached.OnPlayerEmotePre += Observe;
        try
        {
            Assert.Equal("first", Assert.Single(cached.GetDanceList()).Name);
            Assert.Equal(veto, first.Raise());
            FortniteEmotesCapability.Detach(first);
            Assert.Null(capability.Get());
            Assert.Empty(cached.GetDanceList());
            Assert.Equal(HookResult.Continue, first.Raise());

            FortniteEmotesCapability.Attach(capability, second);
            FortniteEmotesCapability.Detach(first);
            Assert.Same(cached, capability.Get());
            Assert.Equal("second", Assert.Single(cached.GetDanceList()).Name);
            Assert.Equal(veto, second.Raise());
            Assert.Equal(expectedObservations, observations);
        }
        finally
        {
            cached.OnPlayerEmotePre -= Veto;
            cached.OnPlayerEmotePre -= Observe;
            FortniteEmotesCapability.Detach(first);
            FortniteEmotesCapability.Detach(second);
        }
    }

    private sealed class Provider(string name) : IFortniteEmotesAPI
    {
        public event IFortniteEmotesAPI.OnPlayerEmoteFunc? OnPlayerEmotePre;
        public HookResult Raise() => OnPlayerEmotePre?.Invoke(null!, new Emote()) ?? HookResult.Continue;
        public List<Emote> GetDanceList() => [new Emote { Name = name }];
        public List<Emote> GetEmoteList() => [];
        public bool IsReadyForDancing(CCSPlayerController player) => true;
        public bool IsDancing(CCSPlayerController player) => false;
        public bool PlayEmote(CCSPlayerController player, string name, ref string error) => true;
        public bool PlayDance(CCSPlayerController player, string name, ref string error) => true;
        public void StopEmote(CCSPlayerController player) { }
    }
}
