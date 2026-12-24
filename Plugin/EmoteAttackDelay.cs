namespace FortniteEmotes;

internal struct EmoteAttackDelay
{
    private float _previous;
    private float? _applied;

    internal void Block(ref float nextAttack, float now)
    {
        // Renew a short delay while dancing. Longer deploy/reload delays take precedence.
        float until = now + 0.125f;
        if (nextAttack >= until)
            return;

        if (nextAttack != _applied)
            _previous = nextAttack;

        _applied = until;
        nextAttack = until;
    }

    internal void Restore(ref float nextAttack)
    {
        if (nextAttack == _applied)
            nextAttack = _previous;

        _applied = null;
    }
}
