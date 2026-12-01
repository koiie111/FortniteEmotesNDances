using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace FortniteEmotes;

public partial class Plugin
{
    private readonly record struct TransmitTarget(int Slot, CsTeam Team, int PawnIndex);

    private void Hook_CheckTransmit(CCheckTransmitInfoList infoList)
    {
        int hideMode = Config.EmoteHidePlayers;
        if (_activeEmotes.Count == 0 || hideMode is < 1 or > 3)
            return;

        int targetCount = 0;
        bool collected = false;
        int maxPlayers = Server.MaxPlayers;
        Span<TransmitTarget> targets = maxPlayers <= 64
            ? stackalloc TransmitTarget[maxPlayers]
            : new TransmitTarget[maxPlayers];

        int recipientCount = infoList.Count;
        for (int i = 0; i < recipientCount; i++)
        {
            var (info, player) = infoList[i];
            if (player is not { IsValid: true } ||
                !_activeBySteamId.TryGetValue(player.SteamID, out var session) || !session.Owns(player) ||
                !player.IsValidPlayer() ||
                player.Pawn.Value?.As<CCSPlayerPawnBase>().PlayerState == CSPlayerState.STATE_OBSERVER_MODE)
                continue;

            if (!collected)
            {
                for (int slot = 0; slot < maxPlayers; slot++)
                {
                    var target = Utilities.GetPlayerFromSlot(slot);
                    if (target is not { IsValid: true, Connected: PlayerConnectedState.Connected, IsHLTV: false } ||
                        target.PlayerPawn.Value is not { IsValid: true } pawn)
                        continue;

                    targets[targetCount++] = new TransmitTarget(slot, target.Team, (int)pawn.Index);
                }

                collected = true;
            }

            var team = player.Team;
            foreach (var target in targets[..targetCount])
            {
                if (target.Slot != session.Slot &&
                    (hideMode == 3 || (hideMode == 1 && team != target.Team) || (hideMode == 2 && team == target.Team)))
                    info.TransmitEntities.Remove(target.PawnIndex);
            }
        }
    }
}
