using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class SettingsStoreTests
{
    private static readonly HotKey ControlK = new(HotKeyModifiers.Control, 'K');

    private static string PathIn(TemporaryStore directory) =>
        Path.Combine(directory.Directory, "settings.json");

    [Fact]
    public void ファイルが無いときは_既定の設定で始まる()
    {
        using var directory = new TemporaryStore();

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(HotKey.Standard, store.Current.HotKey);
        Assert.Empty(store.Current.Plugins);
    }

    [Fact]
    public void 変えた設定は_読み直しても残る()
    {
        using var directory = new TemporaryStore();
        var store = new SettingsStore(PathIn(directory));
        var hotKey = new HotKey(HotKeyModifiers.Control | HotKeyModifiers.Shift, 'K');

        Assert.True(store.Update(settings => settings with { HotKey = hotKey }));

        Assert.Equal(hotKey, new SettingsStore(PathIn(directory)).Current.HotKey);
    }

    [Fact]
    public void 保存先のフォルダが無ければ_作って保存する()
    {
        using var directory = new TemporaryStore();
        var path = Path.Combine(directory.Directory, "sode", "settings.json");

        var saved = new SettingsStore(path).Update(settings => settings with { HotKey = ControlK });

        Assert.True(saved);
        Assert.Equal(ControlK, new SettingsStore(path).Current.HotKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ 壊れている")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "hotKey": "Ctrl+K", "plugins": "C:\\Tools" }""")]
    public void 内容が壊れているときは_既定の設定で始まる(string content)
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(PathIn(directory), content);

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(HotKey.Standard, store.Current.HotKey);
        Assert.Empty(store.Current.Plugins);
    }

    [Fact]
    public void 壊れているファイルは_設定を変えるまで書き換えない()
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(PathIn(directory), "{ 壊れている");

        var store = new SettingsStore(PathIn(directory));
        _ = new PluginPreferences(store);
        Assert.Equal("{ 壊れている", File.ReadAllText(PathIn(directory)));

        store.Update(settings => settings with { HotKey = ControlK });
        Assert.Equal(ControlK, new SettingsStore(PathIn(directory)).Current.HotKey);
    }

    [Theory]
    [InlineData("""{ "modifiers": 0, "virtualKey": 75 }""")]
    [InlineData("""{ "modifiers": 2 }""")]
    [InlineData("""{ "modifiers": 256, "virtualKey": 75 }""")]
    [InlineData("""{ "modifiers": "Ctrl", "virtualKey": 75 }""")]
    [InlineData("\"Ctrl+K\"")]
    [InlineData("null")]
    public void 保存されたホットキーが使えないものでも_それだけが既定になり_ほかの設定は残る(string hotKey)
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(
            PathIn(directory),
            $$"""{ "plugins": { "app": { "key": 1 } }, "hotKey": {{hotKey}} }""");

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(HotKey.Standard, store.Current.HotKey);
        Assert.Single(store.Current.Plugins);
    }

    [Fact]
    public void 知らない値は_保存しても消えない()
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(PathIn(directory), """{ "future": { "x": 1 }, "openFolders": null }""");

        new SettingsStore(PathIn(directory)).Update(settings => settings with { HotKey = ControlK });

        var reopened = new SettingsStore(PathIn(directory)).Current;
        Assert.Equal(ControlK, reopened.HotKey);
        Assert.Equal(1, reopened.Unknown["future"].GetProperty("x").GetInt32());
    }

    [Fact]
    public void 保存できなくても_変更は効き_保存できなかったことが分かる()
    {
        using var directory = new TemporaryStore();
        // 保存先と同じ名前のフォルダがあると、ファイルを置けない。
        Directory.CreateDirectory(PathIn(directory));
        var store = new SettingsStore(PathIn(directory));

        var saved = store.Update(settings => settings with { HotKey = ControlK });

        Assert.False(saved);
        Assert.Equal(ControlK, store.Current.HotKey);
    }
}
