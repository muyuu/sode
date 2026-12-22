using Sode.Core;
using Sode.Core.Tests;
using Sode.Plugin;

namespace Sode.Kit.Tests;

public class PluginRegistryTests
{
    private sealed class FakePlugin(string id) : IPlugin
    {
        public string Id => id;

        public string Title => id;

        public PluginFailureException? Failure { get; set; }

        public IPluginHost Host { get; private set; } = null!;

        public int Opened { get; private set; }

        public List<PluginItem> Ran { get; } = [];

        public void Start(IPluginHost host) => Host = host;

        public void LauncherWillOpen() => Opened++;

        public Task RunAsync(PluginItem item)
        {
            Ran.Add(item);

            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    /// <summary>
    /// 捨てるときに消える履歴を持つランチャーと、2 つのプラグインの名簿。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();
        private readonly History _history;

        public Launcher Launcher { get; }

        public FakePlugin One { get; } = new("one");

        public FakePlugin Two { get; } = new("two");

        public PluginRegistry Registry { get; }

        public Fixture()
        {
            _history = History.Open(_store.Path);
            Launcher = new Launcher(_history, null, null);
            Registry = new PluginRegistry(
                [One, Two], Launcher,
                new PluginPreferences(new SettingsStore(Path.Combine(_store.Directory, "settings.json"))));
            Registry.Start();
        }

        /// <summary>
        /// <paramref name="query"/> を打って先頭を確定し、プラグインに実行させる。
        /// </summary>
        public Task ConfirmAsync(string query)
        {
            Launcher.Open();
            Launcher.SetQuery(query);
            var finished = Assert.IsType<LauncherOutcome.Finished>(Launcher.Confirm());
            var run = Assert.IsType<LauncherAction.Run>(finished.Action);

            return Registry.RunAsync(run.Item, run.PluginId);
        }

        public void Dispose()
        {
            Launcher.Dispose();
            _history.Dispose();
            _store.Dispose();
        }
    }

    private static PluginItem Item(string name) => new(name, name, [], null, new PluginIcon.Symbol("\uE734"));

    [Fact]
    public void 候補は_渡した順でなく_プラグインの順に並ぶ()
    {
        using var fixture = new Fixture();
        fixture.Two.Host.SetItems([Item("Notes")]);
        fixture.One.Host.SetItems([Item("Notes")]);

        fixture.Launcher.SetQuery("notes");

        Assert.Equal(
            new[] { "one", "two" },
            fixture.Launcher.State().Rows.Select(row => Assert.IsType<LauncherRow.Item>(row).PluginId));
    }

    [Fact]
    public async Task 確定した候補は_渡したプラグインだけが_渡したままの形で実行する()
    {
        using var fixture = new Fixture();
        PluginItem[] items =
        [
            new("1", "Notes", [], null, new PluginIcon.File(@"C:\Tools\notes.exe")),
            new("2", "書類", ["Documents"], "フォルダ", new PluginIcon.Folder(@"C:\Documents")),
            new("3", "Star", [], null, new PluginIcon.Symbol("\uE734")),
        ];
        fixture.Two.Host.SetItems(items);

        await fixture.ConfirmAsync("notes");
        await fixture.ConfirmAsync("documents");
        await fixture.ConfirmAsync("star");

        Assert.Equivalent(items, fixture.Two.Ran, strict: true);
        Assert.Equal(items.Select(item => item.Icon), fixture.Two.Ran.Select(item => item.Icon));
        Assert.Empty(fixture.One.Ran);
    }

    [Fact]
    public async Task プラグインの失敗が_そのまま返る()
    {
        using var fixture = new Fixture();
        fixture.One.Host.SetItems([Item("Notes")]);
        fixture.One.Failure = new PluginFailureException("「Notes」を開けませんでした", "見つかりません。");

        var error = await Assert.ThrowsAsync<PluginFailureException>(() => fixture.ConfirmAsync("notes"));

        Assert.Same(fixture.One.Failure, error);
    }

    [Fact]
    public void ランチャーを出すと_すべてのプラグインに伝わる()
    {
        using var fixture = new Fixture();

        fixture.Registry.LauncherWillOpen();

        Assert.Equal(1, fixture.One.Opened);
        Assert.Equal(1, fixture.Two.Opened);
    }

    [Fact]
    public void プラグインには_それぞれの設定が渡る()
    {
        using var fixture = new Fixture();

        fixture.One.Host.Settings.Save("key", "a");

        Assert.True(fixture.One.Host.Settings.TryLoad<string>("key", out var value));
        Assert.Equal("a", value);
        Assert.False(fixture.Two.Host.Settings.TryLoad<string>("key", out _));
    }
}
