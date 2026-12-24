using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Cvars;

namespace FortniteEmotes;

public partial class Plugin
{
    [GameEventHandler(HookMode.Pre)]
    public HookResult OnRoundPreStart(EventRoundPrestart @event, GameEventInfo @info)
    {
        CancelRoundEndStop();
        g_bRoundEnd = false;
        StopAllEmotes();
        EmitSoundExtension.ClearSounds();
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnRoundEnd(EventRoundEnd @event, GameEventInfo @info)
    {
        CancelRoundEndStop();
        g_bRoundEnd = true;

        var roundRestartDelay = ConVar.Find("mp_round_restart_delay")?.GetPrimitiveValue<float>() ?? 7.0f;
        _roundEndStop = AddMapTimer(Math.Max(0.1f, roundRestartDelay - 0.2f), () =>
        {
            _roundEndStop = null;
            StopAllEmotes();
        });
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnRoundFreezeEnd(EventRoundFreezeEnd @event, GameEventInfo @info)
    {
        if (!Config.StopEmoteAfterFreezetimeEnd)
            return HookResult.Continue;

        StopAllEmotes();
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo @info)
    {
        var player = @event.Userid;

        if (player == null || !player.IsValid)
            return HookResult.Continue;

        StopEmote(player, true);

        if (Config.EmoteMenuType == 2)
        {
            uint pawnHandle = player.PlayerPawn.Raw;
            int map = _mapGeneration;
            Server.NextWorldUpdate(() =>
            {
                if (!_pluginUnloading && _mapGeneration == map && player.IsValid && player.PlayerPawn.Raw == pawnHandle &&
                    Menu?.GetMenus(player)?.Any(menu => menu.RequiresFreeze) == true)
                    SetPlayerMoveType(player, MoveType_t.MOVETYPE_OBSOLETE);
            });
        }
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo @info)
    {
        if (_activeEmotes.Count != 0 && @event.Userid is { IsValid: true } player)
            StopEmote(player);

        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerHurt(EventPlayerHurt @event, GameEventInfo @info)
    {
        if (_activeEmotes.Count != 0 && @event.Userid is { IsValid: true } player)
            StopEmote(player);

        return HookResult.Continue;
    }
}
