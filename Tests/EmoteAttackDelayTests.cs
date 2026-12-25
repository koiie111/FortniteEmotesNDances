using Xunit;

namespace FortniteEmotes;

public class EmoteAttackDelayTests
{
    [Fact]
    public void RepeatedTicksRestoreOriginalCooldownOnce()
    {
        var delay = new EmoteAttackDelay();
        float attack = 1.05f;
        delay.Block(ref attack, 1);
        Assert.True(attack > 1.05f);
        delay.Block(ref attack, 2);
        Assert.True(attack > 2);
        delay.Restore(ref attack);
        Assert.Equal(1.05f, attack);
        attack = 4;
        delay.Restore(ref attack);
        Assert.Equal(4f, attack);
    }

    [Fact]
    public void NeverShortensDeployOrReload()
    {
        var delay = new EmoteAttackDelay();
        float attack = 2;
        delay.Block(ref attack, 1);
        Assert.Equal(2f, attack);
        delay.Block(ref attack, 2);
        attack = 5;
        delay.Restore(ref attack);
        Assert.Equal(5f, attack);
    }

    [Fact]
    public void ReplacingTheWeaponPreservesItsOwnCooldown()
    {
        var delay = new EmoteAttackDelay();
        float attack = 0;
        delay.Block(ref attack, 1);
        attack = 1.75f;
        delay.Block(ref attack, 1.7f);
        delay.Restore(ref attack);
        Assert.Equal(1.75f, attack);
    }
}
