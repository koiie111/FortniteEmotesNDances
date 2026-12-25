using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace FortniteEmotes;

// Keep the original entities and their economy attributes. Removing the
// inventory can strip armor, and reissuing by classname loses custom finishes.
internal sealed class EmoteInventory
{
    private const uint NoDraw = (uint)EntityEffects_t.EF_NODRAW;
    private uint? _hiddenWeapon;
    private uint? _pawn;
    private EmoteAttackDelay _delay;

    internal void Update(CCSPlayerPawn pawn)
    {
        if (pawn.WeaponServices is not { } services)
            return;

        var active = services.ActiveWeapon;
        if (_hiddenWeapon != active.Raw)
        {
            ShowWeapon();
            if (active.Value is { IsValid: true } weapon && (weapon.Effects & NoDraw) == 0)
            {
                _hiddenWeapon = active.Raw;
                weapon.Effects |= NoDraw;
                Utilities.SetStateChanged(weapon, "CBaseEntity", "m_fEffects");
            }
        }

        // Block attacks on the pawn so switching or dropping a weapon never
        // leaves that weapon with a dance-specific cooldown.
        var weapons = services.As<CCSPlayer_WeaponServices>();
        _pawn = pawn.EntityHandle.Raw;
        _delay.Block(ref weapons.NextAttack, Server.CurrentTime);
    }

    internal void Restore()
    {
        ShowWeapon();
        if (_pawn is not uint handle)
            return;

        _pawn = null;
        var pawn = new CHandle<CCSPlayerPawn>(handle).Value;
        if (pawn is { IsValid: true } && pawn.WeaponServices is { } services)
            _delay.Restore(ref services.As<CCSPlayer_WeaponServices>().NextAttack);
    }

    private void ShowWeapon()
    {
        if (_hiddenWeapon is not uint handle)
            return;

        _hiddenWeapon = null;
        var weapon = new CHandle<CBasePlayerWeapon>(handle).Value;
        if (weapon is not { IsValid: true } || (weapon.Effects & NoDraw) == 0)
            return;

        weapon.Effects &= ~NoDraw;
        Utilities.SetStateChanged(weapon, "CBaseEntity", "m_fEffects");
    }
}
