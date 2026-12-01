using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace FortniteEmotes;

public partial class Plugin
{
    private sealed class ActiveEmote(CCSPlayerController player, PlayerSettings settings, CDynamicProp animation)
    {
        internal readonly CCSPlayerController Player = player;
        internal readonly ulong SteamId = player.SteamID;
        internal readonly int Slot = player.Slot;
        internal readonly uint ControllerHandle = player.EntityHandle.Raw;
        internal readonly uint PawnHandle = player.PlayerPawn.Raw;
        internal readonly PlayerSettings Settings = settings;
        internal readonly CDynamicProp Animation = animation;
        internal CDynamicProp? Clone;
        internal CDynamicProp? Camera;
        internal LinkedListNode<ActiveEmote>? Node;

        internal bool Owns(CCSPlayerController controller) =>
            controller.EntityHandle.Raw == ControllerHandle && controller.SteamID == SteamId;

        internal bool HasOwner =>
            Player is { IsValid: true, Connected: PlayerConnectedState.Connected, IsBot: false, IsHLTV: false } &&
            Player.SteamID == SteamId;
    }

    private readonly LinkedList<ActiveEmote> _activeEmotes = new();
    private readonly Dictionary<ulong, ActiveEmote> _activeBySteamId = new();
    private readonly Dictionary<uint, ActiveEmote> _animationOutputs = new();
    private bool _tickRegistered;
    private bool _transmitRegistered;
    private bool _listenerRemovalQueued;
    private bool _animationOutputRegistered;
    private int _mapGeneration;

    private void ActivateEmote(ActiveEmote session, bool useAnimationOutput)
    {
        session.Node = _activeEmotes.AddLast(session);
        _activeBySteamId.Add(session.SteamId, session);

        if (useAnimationOutput)
        {
            if (!_animationOutputRegistered)
            {
                HookEntityOutput("prop_dynamic", "OnAnimationDone", EndAnimation);
                _animationOutputRegistered = true;
            }

            _animationOutputs.Add(session.Animation.EntityHandle.Raw, session);
        }

        if (!_tickRegistered)
        {
            RegisterListener<Listeners.OnTick>(OnTick);
            _tickRegistered = true;
        }

        if (!_transmitRegistered && Config.EmoteHidePlayers is >= 1 and <= 3)
        {
            RegisterListener<Listeners.CheckTransmit>(Hook_CheckTransmit);
            _transmitRegistered = true;
        }
    }

    private void DeactivateEmote(ActiveEmote session)
    {
        _activeEmotes.Remove(session.Node!);
        session.Node = null;
        _activeBySteamId.Remove(session.SteamId);
        _animationOutputs.Remove(session.Animation.EntityHandle.Raw);

        // A stop can happen inside the listener's own native callback list.
        if (_activeEmotes.Count != 0 || _listenerRemovalQueued || _pluginUnloading)
            return;

        _listenerRemovalQueued = true;
        Server.NextWorldUpdate(() =>
        {
            _listenerRemovalQueued = false;
            if (!_pluginUnloading && _activeEmotes.Count == 0)
                RemoveEmoteListeners();
        });
    }

    private void RemoveEmoteListeners()
    {
        if (_tickRegistered)
        {
            RemoveListener<Listeners.OnTick>(OnTick);
            _tickRegistered = false;
        }

        if (_transmitRegistered)
        {
            RemoveListener<Listeners.CheckTransmit>(Hook_CheckTransmit);
            _transmitRegistered = false;
        }
    }

    private static CCSPlayerPawn? GetSessionPawn(ActiveEmote session)
    {
        if (!session.HasOwner)
            return null;

        var handle = session.Player.PlayerPawn;
        return handle.Raw == session.PawnHandle ? handle.Value : null;
    }

    private CCSPlayerPawn? GetCurrentSessionPawn(ActiveEmote session) =>
        !_pluginUnloading && session.Node != null ? GetSessionPawn(session) : null;

    private static bool IsAlive(CCSPlayerPawn? pawn) =>
        pawn is { IsValid: true, LifeState: (byte)LifeState_t.LIFE_ALIVE, Health: > 0 };

    private bool HasKitsuneMenu(CCSPlayerController player) =>
        Config.EmoteMenuType == 2 && Menu?.GetMenus(player) is { Count: > 0 };

    public void OnTick()
    {
        int? tick = null;

        for (var node = _activeEmotes.First; node != null;)
        {
            var session = node.Value;
            node = node.Next;
            var pawn = GetSessionPawn(session);
            if (!IsAlive(pawn))
            {
                StopActiveEmote(session);
                continue;
            }

            var player = session.Player;
            if (Config.ForcePlayerVisibility)
                SetPawnInvisible(pawn!);

            if ((Config.EmoteFreezePlayer && Math.Round(pawn!.AbsVelocity.Length2D()) > 350) ||
                ((player.Buttons & g_CancelButtons) != 0 && !HasKitsuneMenu(player)))
            {
                StopActiveEmote(session);
                continue;
            }

            if (Config.CameraMoveable && session.Camera is { IsValid: true } camera)
                UpdatePlayerCamera(camera, player, pawn!, Config.CameraBlockObject);

            if (!Config.EmoteFreezePlayer && session.Animation.IsValid)
                UpdateAnimationPosition(session.Animation, pawn!);

            var weapon = pawn!.WeaponServices?.ActiveWeapon.Value;
            if (weapon is not { IsValid: true })
                continue;

            int now = tick ??= Server.TickCount;
            if (weapon.NextSecondaryAttackTick > now + (64 * 60))
                continue;

            weapon.NextPrimaryAttackTick = now + (64 * 120);
            Utilities.SetStateChanged(weapon, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
            weapon.NextSecondaryAttackTick = now + (64 * 120);
            Utilities.SetStateChanged(weapon, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
        }
    }
}
