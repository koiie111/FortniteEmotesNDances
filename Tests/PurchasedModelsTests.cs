using Xunit;

namespace FortniteEmotes;

public class PurchasedModelsTests
{
    [Theory]
    [InlineData(99, true)]
    [InlineData(100, false)]
    [InlineData(101, false)]
    public void SnapshotHonorsGrantDeadlineIndependentlyOfRefresh(int now, bool active)
    {
        var grants = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase)
        {
            ["DanceMoves"] = 100,
            ["Wave"] = 0
        };
        var snapshot = new PurchasedModels(grants, (ulong)now);
        Assert.Equal(active, snapshot.Contains("dancemoves"));
        Assert.True(snapshot.Contains("Wave"));
        Assert.False(snapshot.Contains("Unknown"));
    }
}
