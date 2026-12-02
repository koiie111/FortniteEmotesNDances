using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace FortniteEmotes;

public partial class Plugin
{
    private void Hook_CheckTransmit(CCheckTransmitInfoList infoList)
    {
        int hideMode = Config.EmoteHidePlayers;
        if (_activeEmotes.Count == 0 || hideMode is < 1 or > 3)
            return;

        List<CCSPlayerController>? targets = null;
        foreach (var (info, player) in infoList)
        {
            if (player is not { IsValid: true, Connected: PlayerConnectedState.Connected } ||
                !_activeBySteamId.TryGetValue(player.SteamID, out var session) ||
                player.EntityHandle.Raw != session.ControllerHandle ||
                player.Pawn.Value?.As<CCSPlayerPawnBase>().PlayerState == CSPlayerState.STATE_OBSERVER_MODE)
                continue;

            targets ??= Utilities.GetPlayers();
            foreach (var target in targets)
            {
                if (target.IsHLTV || target.Slot == session.Slot ||
                    target.PlayerPawn.Value is not { IsValid: true } pawn)
                    continue;

                switch (hideMode)
                {
                    case 1 when player.Team != target.Team:
                    case 2 when player.Team == target.Team:
                    case 3:
                        info.TransmitEntities.Remove((int)pawn.Index);
                        break;
                }
            }
        }
    }
}
