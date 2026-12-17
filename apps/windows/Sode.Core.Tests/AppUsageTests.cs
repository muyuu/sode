namespace Sode.Core.Tests;

public class AppUsageTests
{
    [Fact]
    public void 開いたアプリは_開き直しても_よく開く順に並ぶ()
    {
        using var store = new TemporaryStore();
        AppCandidate[] candidates =
            [.. new[] { "Notes", "Notion", "Mail" }.Select(name => new AppCandidate($"id:{name}", [name]))];
        var now = DateTime.UtcNow;

        using (var usage = AppUsage.Open(store.AppUsagePath))
        {
            usage.Record("id:Notion", now);
        }

        using var reopened = AppUsage.Open(store.AppUsagePath);
        Assert.Equal(new ulong[] { 1, 0 }, reopened.Rank("no", candidates, now));
    }

    [Fact]
    public void 履歴の保存先は_アプリを開いた記録として開けない()
    {
        using var store = new TemporaryStore();
        using (History.Open(store.Path))
        {
        }

        Assert.Throws<AppUsageException.StorageCorrupted>(() => AppUsage.Open(store.Path));
    }
}
