using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class QuitPluginTests
{
    /// <summary>
    /// 捨てるときに消える履歴を持つランチャーに、終了のプラグインだけを登録したもの。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();
        private readonly History _history;
        private readonly Launcher _launcher;
        private readonly PluginRegistry _registry;

        public int Quits { get; private set; }

        public Fixture()
        {
            _history = History.Open(_store.Path);
            _launcher = new Launcher(_history, null, null);
            _registry = new PluginRegistry(
                [new QuitPlugin(() => Quits++)], _launcher,
                new PluginPreferences(new SettingsStore(Path.Combine(_store.Directory, "settings.json"))));
            _registry.Start();
        }

        /// <summary>
        /// <paramref name="query"/> を打ったときに並ぶ、ただ 1 つの候補。
        /// </summary>
        public LauncherRow.Item Match(string query)
        {
            _launcher.Open();
            _launcher.SetQuery(query);

            return Assert.IsType<LauncherRow.Item>(Assert.Single(_launcher.State().Rows));
        }

        /// <summary>
        /// <paramref name="query"/> を打って先頭を確定し、プラグインに実行させる。
        /// </summary>
        public Task ConfirmAsync(string query)
        {
            _launcher.Open();
            _launcher.SetQuery(query);
            var finished = Assert.IsType<LauncherOutcome.Finished>(_launcher.Confirm());
            var run = Assert.IsType<LauncherAction.Run>(finished.Action);

            return _registry.RunAsync(run.Item, run.PluginId);
        }

        public void Dispose()
        {
            _launcher.Dispose();
            _history.Dispose();
            _store.Dispose();
        }
    }

    [Theory]
    [InlineData("sode")]
    [InlineData("終了")]
    [InlineData("quit")]
    [InlineData("exit")]
    public void 終了は_日本語の名前でも英語の名前でも一致する(string query)
    {
        using var fixture = new Fixture();

        Assert.Equal("sode を終了", fixture.Match(query).ItemValue.Name);
    }

    [Fact]
    public void 終了は_空白を入れずに打っても一致する()
    {
        using var fixture = new Fixture();

        Assert.Equal("sode を終了", fixture.Match("sodeを終了する").ItemValue.Name);
    }

    // 変えると、よく使う候補を上に並べる記録が引き継がれない。
    [Fact]
    public void 終了の識別子は_前の記録と同じ()
    {
        using var fixture = new Fixture();

        var row = fixture.Match("終了");

        Assert.Equal("sode", row.PluginId);
        Assert.Equal("quit", row.ItemValue.Id);
    }

    [Fact]
    public void 候補を並べただけでは_終了しない()
    {
        using var fixture = new Fixture();

        fixture.Match("終了");

        Assert.Equal(0, fixture.Quits);
    }

    [Fact]
    public async Task 終了を確定すると_渡した終了の処理が_1_度だけ呼ばれる()
    {
        using var fixture = new Fixture();

        await fixture.ConfirmAsync("終了");

        Assert.Equal(1, fixture.Quits);
    }
}
