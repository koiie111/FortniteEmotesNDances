using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using CSSTimer = CounterStrikeSharp.API.Modules.Timers.Timer;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Core.Translations;
using Microsoft.Extensions.Logging;
using Vector = CounterStrikeSharp.API.Modules.Utils.Vector;
using System.Drawing;
using System.Runtime.InteropServices;
using FortniteEmotes.API;
using System.Numerics;

namespace FortniteEmotes;

public partial class Plugin
{
    public class PlayerSettings
    {
        public int PlayerAlpha { get; set; } = 255;
        public MoveType_t PlayerMoveType { get; set; } = MoveType_t.MOVETYPE_WALK;
        public DateTime Cooldown { get; set; } = DateTime.Now;
        public CSSTimer? Timer { get; set; } = null;
        public CSSTimer? DefaultAnimTimer { get; set; } = null;
        public CSSTimer? SoundTimer { get; set; } = null;
        public string CurrentSound { get; set; } = "";

        public void Reset()
        {
            PlayerAlpha = 255;
            PlayerMoveType = MoveType_t.MOVETYPE_WALK;
            CancelTimers();
            CurrentSound = "";
        }

        internal void CancelTimers()
        {
            Timer?.Kill();
            DefaultAnimTimer?.Kill();
            SoundTimer?.Kill();
            Timer = DefaultAnimTimer = SoundTimer = null;
        }
    }

    public bool PlayEmote(CCSPlayerController target, Emote emote, ref string error, CCSPlayerController? player = null, bool bypassAccess = false)
    {
        switch (Config.EmoteAllowedPeriod)
        {
            case 1:
                if (g_GameRules == null || (!g_GameRules.WarmupPeriod && !g_GameRules.FreezePeriod))
                {
                    error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, "emote.notallowed.warmupftcheck")}";
                    return false;
                }
                break;
            case 2:
                if (g_GameRules == null || (!g_GameRules.WarmupPeriod && !g_GameRules.FreezePeriod && !g_bRoundEnd))
                {
                    error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, "emote.notallowed.warmupftrecheck")}";
                    return false;
                }
                break;
            default:
                break;
        }

        if (!target.IsValidPlayer() || !target.PlayerPawn.IsValidPawnAlive() || target.ControllingBot || target.PlayerPawn.Value!.AbsOrigin == null || target.PlayerPawn.Value.AbsRotation == null || target.PlayerPawn.Value.CameraServices == null)
        {
            error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote{(player == null ? "" : ".player")}.alivecheck")}";
            return false;
        }

        if (target.PlayerPawn.Value.IsScoped)
        {
            error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote{(player == null ? "" : ".player")}.scopecheck")}";
            return false;
        }

        var steamID = target.SteamID;

        if (!bypassAccess && !HasPurchasedAccess(steamID, emote))
        {
            error = $" {Localizer.ForPlayer(target, "emote.prefix")} {Localizer.ForPlayer(target, "emote.no-access")}";
            return false;
        }

        if (!g_PlayerSettings.TryGetValue(steamID, out var settings))
            g_PlayerSettings[steamID] = settings = new PlayerSettings();

        var now = DateTime.Now;

        if (Config.DebugLogs)
            DebugLogs($"{target.PlayerName} cd: {settings.Cooldown} > {now}");

        if (settings.Cooldown > now && player == null)
        {
            error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, "emote.cooldowncheck", (int)(settings.Cooldown - now).TotalSeconds)}";
            return false;
        }

        if (target.Pawn.IsValidPawn())
        {
            if (((PlayerFlags)target.Pawn.Value!.Flags & PlayerFlags.FL_ONGROUND) != PlayerFlags.FL_ONGROUND || (target.PlayerPawn.Value.GroundEntity != null && target.PlayerPawn.Value.GroundEntity.IsValid && target.PlayerPawn.Value.GroundEntity.Index != 0))
            {
                error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote{(player == null ? "" : ".player")}.groundcheck")}";
                return false;
            }
            if (((PlayerFlags)target.Pawn.Value!.Flags & PlayerFlags.FL_DUCKING) == PlayerFlags.FL_DUCKING)
            {
                error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote{(player == null ? "" : ".player")}.duckcheck")}";
                return false;
            }
        }

        // DebugLogs($"GroundEntity Info: {(target.PlayerPawn.Value.GroundEntity == null ? "null" : "not-null")} | {target.PlayerPawn.Value.GroundEntity?.IsValid ?? false} | {target.PlayerPawn.Value.GroundEntity?.Index ?? 1337420}");

        uint pawnHandle = target.PlayerPawn.Raw;
        var result = FortniteEmotesApi.InvokeOnPlayerEmote(target, emote);
        if (result == HookResult.Handled || result == HookResult.Stop)
        {
            string message = $"{Localizer.ForPlayer(player, $"emote.stoppedbyapi")}";

            if (string.IsNullOrEmpty(message))
            {
                error = "";
            }
            else
            {
                error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote.stoppedbyapi")}";
            }
            return false;
        }

        if (!EmotesEnable.Value)
        {
            error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, $"emote{(player == null ? "" : ".player")}.disabledbyadmin")}";
            return false;
        }

        // Snapshot mutable API/config data: the deferred callback must use the model we checked.
        string emoteModel = emote.Model;
        string animationName = emote.AnimationName;
        if (!IsModelAvailable(emoteModel) || !IsModelAvailable(CameraModel))
        {
            error = $" {Localizer.ForPlayer(target, "emote.prefix")} {Localizer.ForPlayer(target, "emote.modelmissing")}";
            return false;
        }

        if (_pluginUnloading || !target.IsValidPlayer() || target.PlayerPawn.Raw != pawnHandle ||
            !target.PlayerPawn.IsValidPawnAlive())
            return false;

        if (_activeBySteamId.TryGetValue(steamID, out var previous))
        {
            DebugLogs("Player already dancing, stopping emote");
            StopActiveEmote(previous);
        }
        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");

        if (prop == null || prop.Entity == null || prop.Entity.Handle == IntPtr.Zero || !prop.IsValid)
        {
            error = $" {Localizer.ForPlayer(player, "emote.prefix")} {Localizer.ForPlayer(player, "emote.unknownerror")}";
            return false;
        }

        string propName = "emoteEnt_" + new Random().Next(1000000, 9999999).ToString();
        prop.Entity.Name = propName;

        prop.CBodyComponent!.SceneNode!.Owner!.Entity!.Flags &= unchecked((uint)~(1 << 2));

        SetCollision(prop, CollisionGroup.COLLISION_GROUP_NEVER, SolidType_t.SOLID_NONE, 12);

        HidePlayerGloves(target);

        SetPropInvisible(prop);

        string model = target.PlayerPawn.Value.GetModel() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(model))
            prop.SetModel(model);

        prop.DispatchSpawn();
        prop.Teleport((Vector3)target.PlayerPawn.Value.AbsOrigin, (Vector3)target.PlayerPawn.Value.AbsRotation);
        prop.UseAnimGraph = false;

        var session = new ActiveEmote(target, settings, prop);
        session.Clone = CreateClone(target, prop, propName, settings);
        if (session.Clone != null)
        {
            settings.PlayerAlpha = target.PlayerPawn.Value!.Render.A;
            Server.NextWorldUpdate(() =>
            {
                var pawn = GetCurrentSessionPawn(session);
                if (IsAlive(pawn))
                    SetPawnInvisible(pawn!);
            });
        }

        ClearPlayerWeapons(target);

        Server.NextWorldUpdate(() =>
        {
            if (!prop.IsValid || !IsAlive(GetCurrentSessionPawn(session)))
                return;

            if (!IsModelAvailable(emoteModel))
            {
                StopActiveEmote(session);
                target.PrintToChat($" {Localizer.ForPlayer(target, "emote.prefix")} {Localizer.ForPlayer(target, "emote.modelmissing")}");
                return;
            }

            prop.SetModel(emoteModel);
            prop.AcceptInput("SetAnimation", value: animationName);
        });

        bool useAnimationOutput = false;
        if (!string.IsNullOrEmpty(emote.DefaultAnimationName))
        {
            if (emote.SetToDefaultAnimationDuration > 0)
            {
                settings.DefaultAnimTimer = AddTimer(emote.SetToDefaultAnimationDuration, () =>
                {
                    if (!prop.IsValid || !IsAlive(GetCurrentSessionPawn(session)))
                        return;

                    settings.DefaultAnimTimer = null;
                    prop.AcceptInput("SetAnimation", value: emote.DefaultAnimationName);

                    if (session.Node != null && emote.AnimationDuration > 0)
                        ScheduleStop(session, emote.AnimationDuration);
                }, TimerFlags.STOP_ON_MAPCHANGE);
            }
            else
            {
                useAnimationOutput = true;
            }
        }
        else if (emote.AnimationDuration > 0)
        {
            ScheduleStop(session, emote.AnimationDuration);
        }
        else
        {
            useAnimationOutput = true;
        }

        session.Camera = SetCam(session);
        ActivateEmote(session, useAnimationOutput);

        if (player == null)
        {
            float cdTime = Config.EmoteCooldown;
            if (cdTime <= 0)
            {
                cdTime = 0.1f;
            }
            settings.Cooldown = now.AddSeconds(cdTime);
            if (Config.DebugLogs) DebugLogs($"{target.PlayerName} added cd: {cdTime}s");
        }

        string emoteName = $"{Localizer.ForPlayer(target, $"{emote.Name}")}";

        target.PrintToChat($" {Localizer.ForPlayer(target, "emote.prefix")} {Localizer.ForPlayer(target, "emote.playing", emoteName)}");

        if (Config.SoundModuleEnabled)
        {
            if (!string.IsNullOrEmpty(emote.Sound))
            {
                if (Config.DebugLogs) DebugLogs("SoundPlayed: " + emote.Sound);
                EmitSound(target, emote.Sound, emote.SoundVolume);
                if (float.IsFinite(emote.LoopSoundAfterSeconds) && emote.LoopSoundAfterSeconds > 0)
                {
                    settings.SoundTimer = AddTimer(Math.Max(0.25f, emote.LoopSoundAfterSeconds), () =>
                    {
                        if (!prop.IsValid || !IsAlive(GetCurrentSessionPawn(session)))
                        {
                            StopActiveEmote(session);
                            return;
                        }

                        if (Config.DebugLogs) DebugLogs("SoundPlayed: " + emote.Sound);
                        EmitSound(target, emote.Sound, emote.SoundVolume);
                    }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
                }
            }
        }

        return true;
    }

    private void ScheduleStop(ActiveEmote session, float delay)
    {
        session.Settings.Timer = AddTimer(delay, () =>
        {
            if (session.Node == null || _pluginUnloading)
                return;

            session.Settings.Timer = null;
            StopActiveEmote(session);
        }, TimerFlags.STOP_ON_MAPCHANGE);
    }

    private bool HasPermision(CCSPlayerController player, List<string> permissions)
    {
        bool bAccess = false;
        foreach (var perm in permissions)
        {
            if (string.IsNullOrEmpty(perm))
            {
                bAccess = true;
                break;
            }
            if (perm[0] == '@' && AdminManager.PlayerHasPermissions(player, perm))
            {
                bAccess = true;
                break;
            }
            else if (perm[0] == '#' && AdminManager.PlayerInGroup(player, perm))
            {
                bAccess = true;
                break;
            }
        }
        return bAccess;
    }

    private CDynamicProp? CreateClone(CCSPlayerController player, CDynamicProp prop, string propName, PlayerSettings settings)
    {
        string model = player.PlayerPawn.Value?.GetModel() ?? string.Empty;
        ulong meshgroupmask = player.PlayerPawn.Value?.GetMeshGroup() ?? 0;

        if (Config.DebugLogs) DebugLogs("Model: " + model);

        if (string.IsNullOrEmpty(model))
        {
            return null;
        }

        var clone = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (clone == null || clone.Entity == null || clone.Entity.Handle == IntPtr.Zero || !clone.IsValid)
        {
            return null;
        }

        clone.Entity.Name = propName + "_clone";
        clone.CBodyComponent!.SceneNode!.Owner!.Entity!.Flags &= unchecked((uint)~(1 << 2));

        clone.SetModel(model);
        if (meshgroupmask != 0)
        {
            clone.SetMeshGroup(meshgroupmask);
        }

        SetCollision(clone, CollisionGroup.COLLISION_GROUP_NEVER, SolidType_t.SOLID_NONE, 12);
        clone.DispatchSpawn();
        clone.Teleport((Vector3)player.PlayerPawn.Value!.AbsOrigin!, (Vector3)player.PlayerPawn.Value.AbsRotation!);
        clone.UseAnimGraph = false;

        clone.AcceptInput("FollowEntity", prop, prop, propName);

        if (Config.EmoteFreezePlayer)
        {
            settings.PlayerMoveType = HasKitsuneMenu(player) ? MoveType_t.MOVETYPE_WALK : player.PlayerPawn.Value.ActualMoveType;
            SetPlayerMoveType(player, MoveType_t.MOVETYPE_OBSOLETE);
        }

        clone.Render = Color.FromArgb(255, 255, 255, 255);
        Utilities.SetStateChanged(clone, "CBaseModelEntity", "m_clrRender");

        return clone;
    }

    public HookResult EndAnimation(CEntityIOOutput output, string name, CEntityInstance activator, CEntityInstance caller, CVariant value, float delay)
    {
        if (_animationOutputs.Count != 0 && caller != null &&
            _animationOutputs.TryGetValue(caller.EntityHandle.Raw, out var session) && caller.IsValid)
            StopActiveEmote(session);

        return HookResult.Continue;
    }

    public bool IsDancing(CCSPlayerController player) =>
        player.IsValidPlayer() && _activeBySteamId.TryGetValue(player.SteamID, out var session) &&
        session.Owns(player);

    public bool IsReadyForDancing(CCSPlayerController player)
    {
        switch (Config.EmoteAllowedPeriod)
        {
            case 1:
                if (g_GameRules == null || (!g_GameRules.WarmupPeriod && !g_GameRules.FreezePeriod))
                {
                    return false;
                }
                break;
            case 2:
                if (g_GameRules == null || (!g_GameRules.WarmupPeriod && !g_GameRules.FreezePeriod && !g_bRoundEnd))
                {
                    return false;
                }
                break;
            default:
                break;
        }

        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return false;

        if (player.Pawn.IsValidPawn())
        {
            if (((PlayerFlags)player.Pawn.Value!.Flags & PlayerFlags.FL_ONGROUND) != PlayerFlags.FL_ONGROUND || (player.PlayerPawn.Value!.GroundEntity != null && player.PlayerPawn.Value.GroundEntity.IsValid && player.PlayerPawn.Value.GroundEntity.Index != 0))
                return false;
            if (((PlayerFlags)player.Pawn.Value!.Flags & PlayerFlags.FL_DUCKING) == PlayerFlags.FL_DUCKING)
                return false;
        }

        if (player.PlayerPawn.Value!.IsScoped)
            return false;

        var steamID = player.SteamID;

        if (!g_PlayerSettings.ContainsKey(steamID))
            g_PlayerSettings[steamID] = new PlayerSettings();

        return !_activeBySteamId.TryGetValue(steamID, out var session) || !session.Owns(player);
    }

    public List<Emote> GetDanceList()
    {
        return Config.EmoteDances.Where(x => !x.IsEmote).ToList();
    }

    public List<Emote> GetEmoteList()
    {
        return Config.EmoteDances.Where(x => x.IsEmote).ToList();
    }

    public void StopAllEmotes()
    {
        while (_activeEmotes.First is { } node)
            StopActiveEmote(node.Value);
    }

    public void StopEmote(CCSPlayerController player, bool force = false)
    {
        if (!player.IsValidPlayer())
            return;

        if (_activeBySteamId.TryGetValue(player.SteamID, out var session) && session.Owns(player))
        {
            StopActiveEmote(session);
        }
        else if (force && g_PlayerSettings.TryGetValue(player.SteamID, out var settings))
        {
            RestorePlayerAfterEmote(player, settings, null);
        }
    }

    private void StopActiveEmote(ActiveEmote session)
    {
        if (session.Node == null)
            return;

        DeactivateEmote(session);
        var settings = session.Settings;
        settings.CancelTimers();
        var pawn = GetSessionPawn(session);
        try
        {
            if (pawn is { IsValid: true })
            {
                if (settings.CurrentSound.Length != 0)
                    session.Player.StopSound(settings.CurrentSound);

                RestorePlayerAfterEmote(session.Player, settings, session.Camera?.EntityHandle.Raw);
            }
        }
        finally
        {
            playerWeapons.Remove(session.Slot);
            playerItems.Remove(session.Slot);
            g_GloveSnapshots.Remove(session.SteamId);
            EmitSoundExtension.ForgetPlayer(session.Player);
            settings.Reset();
            if (session.Clone is { IsValid: true }) session.Clone.Remove();
            if (session.Camera is { IsValid: true }) session.Camera.Remove();
            if (session.Animation.IsValid) session.Animation.Remove();
        }
    }

    private void RestorePlayerAfterEmote(CCSPlayerController player, PlayerSettings settings, uint? oldCamera)
    {
        ResetCam(player, oldCamera);
        GivePlayerWeaponsBack(player);
        SetPlayerVisible(player);

        if (!HasKitsuneMenu(player) && player.PlayerPawn.IsValidPawnAlive() &&
            settings.PlayerMoveType != player.PlayerPawn.Value!.ActualMoveType)
            SetPlayerMoveType(player, settings.PlayerMoveType);

        RestorePlayerGloves(player);

        var activeWeapon = player.PlayerPawn.Value?.WeaponServices?.ActiveWeapon.Value;
        if (activeWeapon is { IsValid: true })
        {
            activeWeapon.NextPrimaryAttackTick = -1;
            Utilities.SetStateChanged(activeWeapon, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
            activeWeapon.NextSecondaryAttackTick = -1;
            Utilities.SetStateChanged(activeWeapon, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
        }
    }

    private static void SetCollision(CBaseEntity entity, CollisionGroup collisionGroup, SolidType_t solidType, byte solidFlags)
    {
        if (entity.Collision == null) return;

        entity.Collision.CollisionAttribute.CollisionGroup = (byte)collisionGroup;
        entity.Collision.CollisionGroup = (byte)collisionGroup;
        entity.Collision.SolidType = solidType;
        entity.Collision.SolidFlags = solidFlags;

        Utilities.SetStateChanged(entity, "CCollisionProperty", "m_CollisionGroup");
        Utilities.SetStateChanged(entity, "CCollisionProperty", "m_collisionAttribute");
        Utilities.SetStateChanged(entity, "CCollisionProperty", "m_nSolidType");
        Utilities.SetStateChanged(entity, "CCollisionProperty", "m_usSolidFlags");

        var collisionRulesChanged = GetCollisionRulesChanged(entity.Handle);

        // Invokes the updated CollisionRulesChanged information to ensure the player's collision is correctly set
        collisionRulesChanged.Invoke(entity.Handle);
    }

    private static readonly int _collisionRulesChangedOffset = GameData.GetOffset("CBaseEntity_CollisionRulesChanged");
    private static VirtualFunctionVoid<nint> GetCollisionRulesChanged(nint handle)
    {
        return new VirtualFunctionVoid<nint>(handle, _collisionRulesChangedOffset);
    }

    private CDynamicProp? SetCam(ActiveEmote session)
    {
        var player = session.Player;
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive() || player.AbsOrigin == null || player.PlayerPawn.Value!.CameraServices == null)
            return null;

        if (!IsModelAvailable(CameraModel))
            return null;

        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (prop == null)
            return null;

        prop.Teleport(CalculatePositionInFront(player, -110, 75), (Vector3)player.PlayerPawn.Value.V_angle);

        prop.Entity!.Name = "cameraProp_" + new Random().Next(1000000, 9999999).ToString();
        prop.CBodyComponent!.SceneNode!.Owner!.Entity!.Flags &= unchecked((uint)~(1 << 2));

        prop.SetModel(CameraModel);

        SetPropInvisible(prop);

        prop.DispatchSpawn();
        prop.Teleport((Vector3)player.PlayerPawn.Value.AbsOrigin!, (Vector3)player.PlayerPawn.Value.V_angle);

        SetCollision(prop, CollisionGroup.COLLISION_GROUP_NEVER, SolidType_t.SOLID_VPHYSICS, 12);

        Server.NextWorldUpdate(() =>
        {
            var pawn = GetCurrentSessionPawn(session);
            if (!prop.IsValid || !IsAlive(pawn) || pawn!.CameraServices is not { } cameraServices)
                return;

            prop.Teleport(CalculatePositionInFront(pawn, -110, 90), (Vector3)pawn.V_angle);
            cameraServices.ViewEntity.Raw = prop.EntityHandle.Raw;
            Utilities.SetStateChanged(pawn, "CBasePlayerPawn", "m_pCameraServices");
        });

        return prop;
    }

    public void ResetCam(CCSPlayerController player) => ResetCam(player, null);

    private void ResetCam(CCSPlayerController player, uint? oldCamera)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive() || player.AbsOrigin == null ||
            player.PlayerPawn.Value!.CameraServices == null)
            return;

        uint pawnHandle = player.PlayerPawn.Raw;
        ulong steamId = player.SteamID;
        int map = _mapGeneration;
        Server.NextWorldUpdate(() =>
        {
            if (_mapGeneration != map || !player.IsValidPlayer() || player.SteamID != steamId ||
                player.PlayerPawn.Raw != pawnHandle || player.PlayerPawn.Value is not { IsValid: true } pawn ||
                pawn.CameraServices is not { } cameraServices)
                return;

            if (oldCamera.HasValue ? cameraServices.ViewEntity.Raw != oldCamera.Value :
                _activeBySteamId.ContainsKey(steamId))
                return;

            cameraServices.ViewEntity.Raw = uint.MaxValue;
            Utilities.SetStateChanged(pawn, "CBasePlayerPawn", "m_pCameraServices");
        });
    }

    private void SetPlayerEffects(CCSPlayerController player, bool set)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        if (set)
        {
            // DebugLogs("Add effects Pre: " + player.PlayerPawn.Value!.Effects);
            var enteffects = player.PlayerPawn.Value!.Effects;

            enteffects |= 1; // This is EF_BONEMERGE
            //enteffects |= 16; // This is EF_NOSHADOW
            //enteffects |= 64; // This is EF_NORECEIVESHADOW
            enteffects |= 128; // This is EF_BONEMERGE_FASTCULL
            enteffects |= 512; // This is EF_PARENT_ANIMATES
            player.PlayerPawn.Value.Effects = enteffects;
            // DebugLogs("Add effects Post: " + player.PlayerPawn.Value!.Effects);
            Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseEntity", "m_fEffects");
        }
        else
        {
            // DebugLogs("Remove effects Pre: " + player.PlayerPawn.Value!.Effects);

            int enteffects = (int)player.PlayerPawn.Value!.Effects;

            enteffects &= ~1; // This is EF_BONEMERGE
            //enteffects &= ~16; // This is EF_NOSHADOW
            //enteffects &= ~64; // This is EF_NORECEIVESHADOW
            enteffects &= ~128; // This is EF_BONEMERGE_FASTCULL
            enteffects &= ~512; // This is EF_PARENT_ANIMATES
            player.PlayerPawn.Value.Effects = (uint)enteffects;
            // DebugLogs("Remove effects Post: " + player.PlayerPawn.Value!.Effects);
            Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseEntity", "m_fEffects");
        }
    }

    private static void SetPropInvisible(CDynamicProp entity)
    {
        if (entity == null || !entity.IsValid)
        {
            return;
        }

        var enteffects = entity.Effects;

        enteffects |= 16; // This is EF_NOSHADOW

        entity.Effects = enteffects;
        Utilities.SetStateChanged(entity, "CBaseEntity", "m_fEffects");

        // Model shadow started to appear after ag2 22/04/26 update
        entity.Render = Color.FromArgb(0, 255, 255, 255);
        Utilities.SetStateChanged(entity, "CBaseModelEntity", "m_clrRender");
    }

    public static void SetPlayerInvisible(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        SetPawnInvisible(player.PlayerPawn.Value!);
    }

    private static readonly Color InvisibleColor = Color.FromArgb(0, 255, 255, 255);

    private static void SetPawnInvisible(CCSPlayerPawn pawn)
    {
        if (pawn.Render == InvisibleColor)
            return;

        pawn.Render = InvisibleColor;
        Utilities.SetStateChanged(pawn, "CBaseModelEntity", "m_clrRender");
    }

    public void SetPlayerVisible(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        var steamID = player.SteamID;
        if (g_PlayerSettings.ContainsKey(steamID))
        {
            player.PlayerPawn.Value!.Render = Color.FromArgb(g_PlayerSettings[steamID].PlayerAlpha, 255, 255, 255);
            Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseModelEntity", "m_clrRender");
        }
        else
        {
            player.PlayerPawn.Value!.Render = Color.FromArgb(255, 255, 255, 255);
            Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseModelEntity", "m_clrRender");
        }
    }

    public static void SetPlayerMoveType(CCSPlayerController player, MoveType_t type)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        player.PlayerPawn.Value!.MoveType = type;
        player.PlayerPawn.Value.ActualMoveType = type;
        Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseEntity", "m_MoveType");
    }

    public string GetWeaponClassname(CBasePlayerWeapon weapon)
    {
        string classname;
        int defIndex = weapon.AttributeManager.Item.ItemDefinitionIndex;

        switch (defIndex)
        {
            case 23:
                {
                    classname = "weapon_mp5sd";
                    break;
                }
            case 41:
                {
                    classname = "weapon_knifegg";
                    break;
                }
            case 42:
                {
                    classname = "weapon_knife";
                    break;
                }
            case 59:
                {
                    classname = "weapon_knife_t";
                    break;
                }
            case 60:
                {
                    classname = "weapon_m4a1_silencer";
                    break;
                }
            case 61:
                {
                    classname = "weapon_usp_silencer";
                    break;
                }
            case 63:
                {
                    classname = "weapon_cz75a";
                    break;
                }
            case 64:
                {
                    classname = "weapon_revolver";
                    break;
                }
            default:
                {
                    classname = weapon.DesignerName;
                    break;
                }
        }
        return classname;
    }

    private void ClearPlayerWeapons(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        var weaponServices = player.PlayerPawn.Value!.WeaponServices;

        if (weaponServices == null)
            return;

        Dictionary<string, List<(int, int)>> weaponsWithAmmo = [];
        Dictionary<int, ushort> itemsWithAmmo = [];

        var myWeapons = weaponServices.MyWeapons;
        foreach (var gun in myWeapons)
        {
            var weapon = gun.Value;
            if (weapon != null)
            {
                int clip1 = weapon.Clip1;
                int reservedAmmo = weapon.ReserveAmmo[0];

                var weaponName = GetWeaponClassname(weapon);

                if (!weaponsWithAmmo.TryGetValue(weaponName, out var value))
                {
                    value = [];
                    weaponsWithAmmo.Add(weaponName, value);
                }

                value.Add((clip1, reservedAmmo));
                weapon?.AddEntityIOEvent("Kill", weapon, null, "", 0.1f);
            }
        }
        for (int i = 0; i < 32; i++)
        {
            itemsWithAmmo.Add(i, weaponServices.Ammo[i]);
        }
        playerWeapons[player.Slot] = weaponsWithAmmo;
        playerItems[player.Slot] = itemsWithAmmo;
    }

    private void GivePlayerWeaponsBack(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        var weaponServices = player.PlayerPawn.Value!.WeaponServices;

        if (weaponServices == null)
            return;

        if (playerWeapons.TryGetValue(player.Slot, out var weaponsWithAmmo) && playerItems.TryGetValue(player.Slot, out var itemsWithAmmo))
        {
            foreach (var weapon in weaponsWithAmmo)
            {
                foreach (var ammo in weapon.Value)
                {
                    try
                    {
                        var newWeapon = new CBasePlayerWeapon(player.GiveNamedItem(weapon.Key));
                        if (newWeapon == null) continue;
                        Server.NextWorldUpdate(() =>
                        {
                            if (!newWeapon.IsValid) return;

                            try
                            {
                                newWeapon.Clip1 = ammo.Item1;
                                newWeapon.ReserveAmmo[0] = ammo.Item2;
                            }
                            catch (Exception ex)
                            {
                                Logger.LogWarning("Error setting weapon properties: " + ex.Message);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning("Error giving weapon: " + ex.Message);
                    }
                }
            }

            foreach (var item in itemsWithAmmo)
            {
                weaponServices.Ammo[item.Key] = item.Value;
            }
        }
        playerWeapons.Remove(player.Slot);
        playerItems.Remove(player.Slot);
    }

    private static void SetPlayerWeaponVisible(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        var playerPawnValue = player.PlayerPawn.Value;

        var activeWeapon = playerPawnValue!.WeaponServices?.ActiveWeapon.Value;
        if (activeWeapon != null && activeWeapon.IsValid)
        {
            activeWeapon.Render = Color.FromArgb(255, 255, 255, 255);
            activeWeapon.ShadowStrength = 1.0f;
            Utilities.SetStateChanged(activeWeapon, "CBaseModelEntity", "m_clrRender");
        }

        var myWeapons = playerPawnValue.WeaponServices?.MyWeapons;
        if (myWeapons != null)
        {
            foreach (var gun in myWeapons)
            {
                var weapon = gun.Value;
                if (weapon != null)
                {
                    weapon.Render = Color.FromArgb(255, 255, 255, 255);
                    weapon.ShadowStrength = 1.0f;
                    Utilities.SetStateChanged(weapon, "CBaseModelEntity", "m_clrRender");
                }
            }
        }
    }

    // Stopped working after 15/10/2025 patch
    private static void SetPlayerWeaponInvisible(CCSPlayerController player)
    {
        if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
            return;

        var playerPawnValue = player.PlayerPawn.Value;

        var activeWeapon = playerPawnValue!.WeaponServices?.ActiveWeapon.Value;
        if (activeWeapon != null && activeWeapon.IsValid)
        {
            activeWeapon.Render = Color.FromArgb(0, 255, 255, 255);
            activeWeapon.ShadowStrength = 0.0f;
            Utilities.SetStateChanged(activeWeapon, "CBaseModelEntity", "m_clrRender");
        }

        var myWeapons = playerPawnValue.WeaponServices?.MyWeapons;
        if (myWeapons != null)
        {
            foreach (var gun in myWeapons)
            {
                var weapon = gun.Value;
                if (weapon != null)
                {
                    weapon.Render = Color.FromArgb(0, 255, 255, 255);
                    weapon.ShadowStrength = 0.0f;
                    Utilities.SetStateChanged(weapon, "CBaseModelEntity", "m_clrRender");
                }
            }
        }
    }

    private class GloveSnapshot
    {
        public uint PawnHandle { get; init; }
        public ushort ItemDefinitionIndex { get; init; }
        public List<(ushort Index, float Value)> DynamicAttributes { get; init; } = new();
        public List<(ushort Index, float Value)> StaticAttributes { get; init; } = new();
        public bool HasAttributes => DynamicAttributes.Count > 0 || StaticAttributes.Count > 0;
    }

    private readonly Dictionary<ulong, GloveSnapshot> g_GloveSnapshots = new();

    // Glove skins (e.g. from WeaponPaints) only use these attributes
    private static readonly Dictionary<ushort, string> GloveAttributeNames = new()
    {
        { 6, "set item texture prefab" },
        { 7, "set item texture seed" },
        { 8, "set item texture wear" },
    };

    private static MemoryFunctionVoid<nint, string, float>? _setOrAddAttributeValueByName;
    private static bool _setOrAddAttributeValueByNameLoaded = false;

    private MemoryFunctionVoid<nint, string, float>? GetSetOrAddAttributeValueByName()
    {
        if (_setOrAddAttributeValueByNameLoaded)
            return _setOrAddAttributeValueByName;

        _setOrAddAttributeValueByNameLoaded = true;

        // Signature is shipped by WeaponPaints in its gamedata
        try
        {
            var signature = GameData.GetSignature("CAttributeList_SetOrAddAttributeValueByName");
            if (!string.IsNullOrEmpty(signature))
            {
                _setOrAddAttributeValueByName = new MemoryFunctionVoid<nint, string, float>(signature);
                return _setOrAddAttributeValueByName;
            }
        }
        catch (Exception ex)
        {
            DebugLogs($"Failed to load CAttributeList_SetOrAddAttributeValueByName: {ex.Message}");
        }

        Logger.LogWarning("CAttributeList_SetOrAddAttributeValueByName signature not found, custom gloves will not be touched during emotes.");
        return null;
    }

    // NetworkedVector<T> only enumerates CHandle<T>, so read the CUtlVector<CEconItemAttribute> manually
    private static unsafe List<(ushort Index, float Value)>? ReadAttributes(CAttributeList list)
    {
        var vector = list.Attributes;
        int count = vector.Count;
        if (count == 0)
            return new();
        if (count < 0 || count > 64)
            return null;

        int elementSize = Schema.GetClassSize("CEconItemAttribute");
        nint memory = *(nint*)(vector.Handle + 8);
        if (elementSize <= 0 || memory == IntPtr.Zero)
            return null;

        var result = new List<(ushort, float)>(count);
        for (int i = 0; i < count; i++)
        {
            var attribute = new CEconItemAttribute(memory + i * elementSize);
            result.Add((attribute.AttributeDefinitionIndex, attribute.Value));
        }
        return result;
    }

    private void HidePlayerGloves(CCSPlayerController player)
    {
        if (!Config.EmoteGlovesFix)
            return;

        try
        {
            if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
                return;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null)
                return;

            CEconItemView item = pawn.EconGloves;

            var dynamicAttributes = ReadAttributes(item.NetworkedDynamicAttributes);
            var staticAttributes = ReadAttributes(item.AttributeList);

            // Unable to remember the gloves, so leave them untouched
            if (dynamicAttributes == null || staticAttributes == null)
                return;

            // Only known glove attributes can be given back
            if (dynamicAttributes.Concat(staticAttributes).Any(a => !GloveAttributeNames.ContainsKey(a.Index)))
                return;

            var snapshot = new GloveSnapshot
            {
                PawnHandle = pawn.EntityHandle.Raw,
                ItemDefinitionIndex = item.ItemDefinitionIndex,
                DynamicAttributes = dynamicAttributes,
                StaticAttributes = staticAttributes,
            };

            // Keep an older snapshot if gloves are still cleared by us on the same pawn
            if (!snapshot.HasAttributes && g_GloveSnapshots.TryGetValue(player.SteamID, out var existing) && existing.PawnHandle == pawn.EntityHandle.Raw)
                snapshot = existing;

            // Clearing custom gloves is only safe when we are able to give them back
            if (snapshot.HasAttributes && GetSetOrAddAttributeValueByName() == null)
                return;

            g_GloveSnapshots[player.SteamID] = snapshot;

            item.NetworkedDynamicAttributes.Attributes.RemoveAll();
            item.AttributeList.Attributes.RemoveAll();

            RefreshGlovesModel(pawn);
        }
        catch (Exception ex)
        {
            g_GloveSnapshots.Remove(player.SteamID);
            Logger.LogWarning("Failed to hide gloves for emote: {0}", ex.Message);
        }
    }

    private void RestorePlayerGloves(CCSPlayerController player)
    {
        if (!g_GloveSnapshots.Remove(player.SteamID, out var snapshot))
            return;

        try
        {
            if (!player.IsValidPlayer() || !player.PlayerPawn.IsValidPawnAlive())
                return;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || pawn.EntityHandle.Raw != snapshot.PawnHandle)
                return;

            CEconItemView item = pawn.EconGloves;

            // Gloves were changed meanwhile (e.g. re-given by WeaponPaints), leave them as is
            if (item.ItemDefinitionIndex != snapshot.ItemDefinitionIndex
                || item.NetworkedDynamicAttributes.Attributes.Count > 0
                || item.AttributeList.Attributes.Count > 0)
                return;

            if (snapshot.HasAttributes)
            {
                var setAttribute = GetSetOrAddAttributeValueByName();
                if (setAttribute == null)
                    return;

                foreach (var (index, value) in snapshot.DynamicAttributes)
                    setAttribute.Invoke(item.NetworkedDynamicAttributes.Handle, GloveAttributeNames[index], value);

                foreach (var (index, value) in snapshot.StaticAttributes)
                    setAttribute.Invoke(item.AttributeList.Handle, GloveAttributeNames[index], value);

                item.Initialized = true;
            }

            RefreshGlovesModel(pawn);
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Failed to restore gloves after emote: {0}", ex.Message);
        }
    }

    private void RefreshGlovesModel(CCSPlayerPawn pawn)
    {
        SetBodygroup(pawn, "first_or_third_person", 0);

        AddTimer(0.2f, () =>
        {
            if (pawn == null || !pawn.IsValid)
                return;

            SetBodygroup(pawn, "first_or_third_person", 1);
        }, TimerFlags.STOP_ON_MAPCHANGE);
    }

    private void SetBodygroup(CCSPlayerPawn pawn, string group, int value)
    {
        pawn.AcceptInput("SetBodygroup", value: $"{group},{value}");
    }

    public static void UpdateCamera(CDynamicProp cameraProp, CCSPlayerController target, bool blockcamera = true)
    {
        if (target.IsValidPlayer() && target.PlayerPawn.IsValidPawnAlive())
            UpdatePlayerCamera(cameraProp, target, target.PlayerPawn.Value!, blockcamera);
    }

    private static void UpdatePlayerCamera(CDynamicProp cameraProp, CCSPlayerController player, CCSPlayerPawn pawn, bool blockCamera)
    {
        if (player.AbsOrigin == null || pawn.AbsOrigin is not { } origin || cameraProp.AbsOrigin is not { } cameraOrigin)
            return;

        Vector3 angles = (Vector3)pawn.V_angle;
        Vector3 positionBehind = blockCamera
            ? CalculateSafeCameraPosition((Vector3)origin, angles.Y, 110f, 75f)
            : CalculatePositionInFront((Vector3)origin, pawn.EyeAngles!.Y, -110f, 75f);
        cameraProp.Teleport(Lerp((Vector3)cameraOrigin, positionBehind, blockCamera ? 0.3f : 0.1f), angles);
    }

    public static void UpdateAnimProp(CDynamicProp animProp, CCSPlayerController target)
    {
        if (target.IsValidPlayer() && target.PlayerPawn.IsValidPawnAlive())
            UpdateAnimationPosition(animProp, target.PlayerPawn.Value!);
    }

    private static void UpdateAnimationPosition(CDynamicProp animProp, CCSPlayerPawn pawn)
    {
        if (pawn.AbsOrigin is { } origin && pawn.AbsRotation is { } rotation)
            animProp.Teleport((Vector3)origin, (Vector3)rotation);
    }

    public static Vector3 CalculatePositionInFront(CCSPlayerController player, float offSetXY, float offSetZ = 0) =>
        CalculatePositionInFront(player.PlayerPawn.Value!, offSetXY, offSetZ);

    private static Vector3 CalculatePositionInFront(CCSPlayerPawn pawn, float offsetXY, float offsetZ) =>
        CalculatePositionInFront((Vector3)pawn.AbsOrigin!, pawn.EyeAngles!.Y, offsetXY, offsetZ);

    private static Vector3 CalculatePositionInFront(Vector3 origin, float yaw, float offsetXY, float offsetZ)
    {
        float radians = (float)(yaw * Math.PI / 180.0);
        return new Vector3(
            origin.X + offsetXY * (float)Math.Cos(radians),
            origin.Y + offsetXY * (float)Math.Sin(radians),
            origin.Z + offsetZ);
    }

    public static readonly Vector __eyePos = new();
    public static readonly Vector __camPos = new();

    public static Vector3 CalculateSafeCameraPosition(CCSPlayerController player, float desiredDistance, float verticalOffset)
    {
        var pawn = player.PlayerPawn.Value;
        return pawn?.AbsOrigin is { } origin
            ? CalculateSafeCameraPosition((Vector3)origin, pawn.V_angle.Y, desiredDistance, verticalOffset)
            : Vector3.Zero;
    }

    private static Vector3 CalculateSafeCameraPosition(Vector3 pawnPosition, float yaw, float desiredDistance, float verticalOffset)
    {
        float yawRadians = yaw * (float)Math.PI / 180f;
        var backwardDir = new Vector3(-MathF.Cos(yawRadians), -MathF.Sin(yawRadians), 0);
        var eyePos = pawnPosition + new Vector3(0, 0, verticalOffset);
        var targetCamPos = eyePos + backwardDir * desiredDistance;

        __camPos.X = targetCamPos.X;
        __camPos.Y = targetCamPos.Y;
        __camPos.Z = targetCamPos.Z;
        __eyePos.X = eyePos.X;
        __eyePos.Y = eyePos.Y;
        __eyePos.Z = eyePos.Z;

        var result = Trace.TraceEndShape(__eyePos, __camPos, null, CameraTraceOptions);
        if (!result.DidHit())
            return targetCamPos;

        float distanceToWall = ((Vector3)result.EndPos - eyePos).Length();
        float clampedDistance = Math.Clamp(distanceToWall - 10f, 10f, desiredDistance);
        return eyePos + backwardDir * clampedDistance;
    }

    private static readonly TraceOptions CameraTraceOptions = new()
    {
        InteractsAs = Contents.Solid,
        InteractsWith = Contents.PhysicsProp | Contents.BlockLos | Contents.WorldGeometry | Contents.CsgoOpaque,
    };

    public static Vector3 GetPosition(CDynamicProp prop)
    {
        return (Vector3)prop.AbsOrigin!;
    }

    public static Vector3 Lerp(Vector3 from, Vector3 to, float t)
    {
        Vector3 vector = new Vector3
        {
            X = from.X + (to.X - from.X) * t,
            Y = from.Y + (to.Y - from.Y) * t,
            Z = from.Z + (to.Z - from.Z) * t
        };

        return vector;
    }

    private void EmitSound(CCSPlayerController player, string sound, float volume = 1f, float pitch = 1f)
    {
        if (g_PlayerSettings.ContainsKey(player.SteamID))
        {
            if (!string.IsNullOrEmpty(g_PlayerSettings[player.SteamID].CurrentSound))
            {
                player.StopSound(g_PlayerSettings[player.SteamID].CurrentSound);
            }
            g_PlayerSettings[player.SteamID].CurrentSound = sound;
        }
        player.EmitEmoteSound(sound, volume);
    }

    private void DebugLogs(string message)
    {
        if (Config.DebugLogs)
            Logger.LogInformation(message);
    }

    private bool IsCS2FixesInstalled()
    {
        string vdfPath = Path.Combine(Server.GameDirectory, "csgo", "addons/metamod", "cs2fixes.vdf");
        string binaryPath = Path.Combine(Server.GameDirectory, "csgo", "addons/cs2fixes/bin", RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win64/cs2fixes.dll" : "linuxsteamrt64/cs2fixes.so");

        return File.Exists(vdfPath) && File.Exists(binaryPath);
    }

    private readonly string[] _requiredShared = ["FortniteEmotesNDancesAPI", "KitsuneMenu"];
    private bool AreAllDependaciesInstalled(ref string error)
    {
        string vdfPath = Path.Combine(Server.GameDirectory, "csgo", "addons/metamod", "multiaddonmanager.vdf");
        string binaryPath = Path.Combine(Server.GameDirectory, "csgo", "addons/multiaddonmanager/bin", RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "multiaddonmanager.dll" : "multiaddonmanager.so");

        if (!File.Exists(vdfPath) || !File.Exists(binaryPath))
        {
            error = "MultiAddonManager is not installed.";
            return false;
        }

        foreach (var depen in _requiredShared)
        {
            string dllPath = Path.Combine(Server.GameDirectory, "csgo", "addons/counterstrikesharp/shared", depen, $"{depen}.dll");

            if (!File.Exists(dllPath))
            {
                error = $"{depen} is not installed.";
                return false;
            }
        }
        return true;
    }
}

internal static class CBaseModelEntityEx
{
    internal static CSkeletonInstance? GetSkeletonInstance(this CBaseModelEntity entity)
    {
        return entity.CBodyComponent?.SceneNode?.As<CSkeletonInstance>();
    }
    internal static string? GetModel(this CBaseModelEntity entity)
    {
        return entity.GetSkeletonInstance()?.ModelState.ModelName;
    }
    internal static ulong? GetMeshGroup(this CBaseModelEntity entity)
    {
        return entity.GetSkeletonInstance()?.ModelState.MeshGroupMask;
    }
    internal static void SetMeshGroup(this CBaseModelEntity entity, ulong mesh)
    {
        var skeleton = entity.GetSkeletonInstance();

        if (skeleton == null) return;

        skeleton.ModelState.MeshGroupMask = mesh;
        Utilities.SetStateChanged(entity, "CBaseEntity", "m_CBodyComponent");
    }
}

internal static class CCSPlayerControllerEx
{
    internal static bool IsValidPlayer(this CCSPlayerController? controller)
    {
        return controller != null
        && controller.Entity != null
        && controller.Entity.Handle != IntPtr.Zero
        && controller.IsValid
        && controller.Connected == PlayerConnectedState.Connected
        && !controller.IsHLTV
        && !controller.IsBot;
    }
}

internal static class CHandleCCSPlayerPawnEx
{
    internal static bool IsValidPawn(this CHandle<CCSPlayerPawn>? pawn)
    {
        return pawn != null
        && pawn.IsValid
        && pawn.Value != null
        && pawn.Value.IsValid
        && pawn.Value.WeaponServices != null
        && pawn.Value.WeaponServices.MyWeapons != null;
    }

    internal static bool IsValidPawnAlive(this CHandle<CCSPlayerPawn>? pawn)
    {
        return IsValidPawn(pawn) && pawn!.Value!.LifeState == (byte)LifeState_t.LIFE_ALIVE && pawn.Value.Health > 0;
    }
}

internal static class CHandleCBasePlayerPawnEx
{
    internal static bool IsValidPawn(this CHandle<CBasePlayerPawn>? pawn)
    {
        return pawn != null
        && pawn.IsValid
        && pawn.Value != null
        && pawn.Value.IsValid;
    }

    internal static bool IsValidPawnAlive(this CHandle<CBasePlayerPawn>? pawn)
    {
        return IsValidPawn(pawn) && pawn!.Value!.LifeState == (byte)LifeState_t.LIFE_ALIVE && pawn.Value.Health > 0;
    }
}

internal static class CHandleCBasePlayerWeaponEx
{
    internal static bool IsValidWeapon(this CHandle<CBasePlayerWeapon>? weapon)
    {
        return weapon != null
        && weapon.IsValid
        && weapon.Value != null
        && weapon.Value.IsValid
        && weapon.Value.Entity != null
        && !string.IsNullOrEmpty(weapon.Value.DesignerName);
    }
}

public static class EmitSoundExtension
{
    // player -> soundName -> guid
    private static readonly Dictionary<uint, Dictionary<string, uint>> _playerSounds = new();

    public static void ClearSounds()
    {
        _playerSounds.Clear();
    }

    internal static void ForgetPlayer(CCSPlayerController player) => _playerSounds.Remove(player.EntityHandle.Raw);

    public static void EmitEmoteSound(this CCSPlayerController player, string soundName, float volume = 1f)
    {
        var guid = player.EmitSound(soundName, volume: volume);

        uint handle = player.EntityHandle.Raw;
        if (!_playerSounds.TryGetValue(handle, out var sounds))
            _playerSounds[handle] = sounds = new Dictionary<string, uint>();

        sounds[soundName] = guid;
    }

    public static void StopSound(this CCSPlayerController player, string soundName)
    {
        if (player == null || !player.IsValid || player.PlayerPawn.Value == null || !player.PlayerPawn.Value.IsValid)
        {
            throw new ArgumentException("Player is not valid.");
        }

        if (_playerSounds.TryGetValue(player.EntityHandle.Raw, out var soundMap) && soundMap.TryGetValue(soundName, out var guid))
        {
            // GE_SosStopSoundEvent
            UserMessage message = UserMessage.FromId(209);
            message.SetUInt("soundevent_guid", guid);
            message.Recipients.Add(player);
            message.Send();

            soundMap.Remove(soundName);
        }
        else
        {
            Server.PrintToConsole($"[FortniteEmotes] Unable to call StopSound for sound '{soundName}' for player {player.PlayerName}.");
        }
    }
}
