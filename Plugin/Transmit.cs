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
        bool multipleDancers = _activeEmotes.Count > 1;
        Span<TransmitTarget> targets = !multipleDancers
            ? Span<TransmitTarget>.Empty
            : maxPlayers <= 64 ? stackalloc TransmitTarget[maxPlayers] : new TransmitTarget[maxPlayers];

        int recipientCount = infoList.Count;
        for (int i = 0; i < recipientCount; i++)
        {
            var (info, player) = infoList[i];
            if (player is not { IsValid: true } ||
                !_activeBySteamId.TryGetValue(player.SteamID, out var session) ||
                player.EntityHandle.Raw != session.ControllerHandle ||
                player.Connected != PlayerConnectedState.Connected ||
                player.Pawn.Value?.As<CCSPlayerPawnBase>().PlayerState == CSPlayerState.STATE_OBSERVER_MODE)
                continue;

            var team = hideMode == 3 ? CsTeam.None : player.Team;
            if (collected)
            {
                foreach (var target in targets[..targetCount])
                {
                    if (target.Slot != session.Slot && ShouldHidePlayer(hideMode, team, target.Team))
                        info.TransmitEntities.Remove(target.PawnIndex);
                }

                continue;
            }

            for (int slot = 0; slot < maxPlayers; slot++)
            {
                if (slot == session.Slot && !multipleDancers)
                    continue;

                var target = Utilities.GetPlayerFromSlot(slot);
                if (target is not { IsValid: true, Connected: PlayerConnectedState.Connected, IsHLTV: false } ||
                    target.PlayerPawn.Value is not { IsValid: true } pawn)
                    continue;

                var targetTeam = hideMode == 3 ? CsTeam.None : target.Team;
                int pawnIndex = (int)pawn.Index;
                if (multipleDancers)
                    targets[targetCount++] = new TransmitTarget(slot, targetTeam, pawnIndex);
                if (slot != session.Slot && ShouldHidePlayer(hideMode, team, targetTeam))
                    info.TransmitEntities.Remove(pawnIndex);
            }

            collected = multipleDancers;
        }
    }

    private static bool ShouldHidePlayer(int hideMode, CsTeam recipientTeam, CsTeam targetTeam) =>
        hideMode == 3 || (hideMode == 1 ? recipientTeam != targetTeam : recipientTeam == targetTeam);
}
