using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using FortniteEmotes.API;
using Xunit;

namespace FortniteEmotes.Tests;

public class CapabilityReloadTests
{
    [Fact]
    public void CachedConsumerAndSubscriptionFollowReplacementProvider()
    {
        var capability = new PluginCapability<IFortniteEmotesAPI>("FortniteEmotes");
        var first = new Provider("first");
        var second = new Provider("second");
        FortniteEmotesCapability.Attach(capability, first);
        var cached = Assert.IsAssignableFrom<IFortniteEmotesAPI>(capability.Get());
        HookResult Veto(CCSPlayerController player, Emote emote) => HookResult.Stop;
        cached.OnPlayerEmotePre += Veto;
        try
        {
            Assert.Equal("first", Assert.Single(cached.GetDanceList()).Name);
            Assert.Equal(HookResult.Stop, first.Raise());
            FortniteEmotesCapability.Detach(first);
            Assert.Null(capability.Get());
            Assert.Empty(cached.GetDanceList());
            Assert.Equal(HookResult.Continue, first.Raise());

            FortniteEmotesCapability.Attach(capability, second);
            FortniteEmotesCapability.Detach(first);
            Assert.Same(cached, capability.Get());
            Assert.Equal("second", Assert.Single(cached.GetDanceList()).Name);
            Assert.Equal(HookResult.Stop, second.Raise());
        }
        finally
        {
            cached.OnPlayerEmotePre -= Veto;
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
