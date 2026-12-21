using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class SettingsStoreTests
{
    private static string PathIn(TemporaryStore directory) =>
        Path.Combine(directory.Directory, "settings.json");

    [Fact]
    public void ファイルが無いときは_既定の設定で始まる()
    {
        using var directory = new TemporaryStore();

        var store = new SettingsStore(PathIn(directory));

        Assert.Empty(store.Current.AppFolders);
    }

    [Fact]
    public void 変えた設定は_読み直しても残る()
    {
        using var directory = new TemporaryStore();
        var store = new SettingsStore(PathIn(directory));

        var saved = store.Update(settings => settings with
        {
            AppFolders = [new(@"C:\道具", true), new(@"D:\Tools", false)],
        });

        Assert.True(saved);
        Assert.Equal(
            new AppFolder[] { new(@"C:\道具", true), new(@"D:\Tools", false) },
            new SettingsStore(PathIn(directory)).Current.AppFolders);
    }

    [Fact]
    public void 保存先のフォルダが無ければ_作って保存する()
    {
        using var directory = new TemporaryStore();
        var path = Path.Combine(directory.Directory, "sode", "settings.json");

        var saved = new SettingsStore(path).Update(
            settings => settings with { AppFolders = [new(@"C:\Tools", false)] });

        Assert.True(saved);
        Assert.Single(new SettingsStore(path).Current.AppFolders);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ 壊れている")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "appFolders": "C:\\Tools" }""")]
    public void 内容が壊れているときは_既定の設定で始まる(string content)
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(PathIn(directory), content);

        var store = new SettingsStore(PathIn(directory));

        Assert.Empty(store.Current.AppFolders);
    }

    [Fact]
    public void 壊れているファイルは_設定を変えるまで書き換えない()
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(PathIn(directory), "{ 壊れている");

        var store = new SettingsStore(PathIn(directory));
        Assert.Equal("{ 壊れている", File.ReadAllText(PathIn(directory)));

        store.Update(settings => settings with { AppFolders = [new(@"C:\Tools", false)] });
        Assert.Single(new SettingsStore(PathIn(directory)).Current.AppFolders);
    }

    [Fact]
    public void 値の欠けた項目と_知らない項目があっても_読めるところを読む()
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(
            PathIn(directory),
            """
            {
              "future": { "x": 1 },
              "appFolders": [
                { "path": "C:\\Tools" },
                { "includesSubfolders": true },
                { "path": " " },
                null
              ]
            }
            """);

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(new AppFolder[] { new(@"C:\Tools", false) }, store.Current.AppFolders);
    }

    [Fact]
    public void ホットキーは_読み直しても残り_保存していなければ既定になる()
    {
        using var directory = new TemporaryStore();
        var store = new SettingsStore(PathIn(directory));
        Assert.Equal(HotKey.Standard, store.Current.HotKey);

        var hotKey = new HotKey(HotKeyModifiers.Control | HotKeyModifiers.Shift, 'K');
        store.Update(settings => settings with { HotKey = hotKey });

        Assert.Equal(hotKey, new SettingsStore(PathIn(directory)).Current.HotKey);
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
            $$"""{ "appFolders": [{ "path": "C:\\Tools" }], "hotKey": {{hotKey}} }""");

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(HotKey.Standard, store.Current.HotKey);
        Assert.Single(store.Current.AppFolders);
    }

    [Fact]
    public void 開くフォルダは_読み直しても残り_空の登録も空のまま残る()
    {
        using var directory = new TemporaryStore();
        var store = new SettingsStore(PathIn(directory));
        Assert.Null(store.Current.OpenFolders);

        store.Update(settings => settings with { OpenFolders = [@"C:\道具", @"D:\Projects"] });
        Assert.Equal(
            new[] { @"C:\道具", @"D:\Projects" }, new SettingsStore(PathIn(directory)).Current.OpenFolders);

        store.Update(settings => settings with { OpenFolders = [] });
        var reopened = new SettingsStore(PathIn(directory)).Current.OpenFolders;
        Assert.NotNull(reopened);
        Assert.Empty(reopened);
    }

    [Theory]
    [InlineData("\"C:\\\\Tools\"")]
    [InlineData("[1, 2]")]
    [InlineData("null")]
    public void 保存された開くフォルダが壊れていても_それだけが保存していない扱いになり_ほかの設定は残る(string openFolders)
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(
            PathIn(directory),
            $$"""{ "appFolders": [{ "path": "C:\\Tools" }], "openFolders": {{openFolders}} }""");

        var store = new SettingsStore(PathIn(directory));

        Assert.Null(store.Current.OpenFolders);
        Assert.Single(store.Current.AppFolders);
    }

    [Fact]
    public void 開くフォルダの空のパスは_読み飛ばす()
    {
        using var directory = new TemporaryStore();
        File.WriteAllText(
            PathIn(directory), """{ "openFolders": ["C:\\Tools", " ", null] }""");

        var store = new SettingsStore(PathIn(directory));

        Assert.Equal(new[] { @"C:\Tools" }, store.Current.OpenFolders);
    }

    [Fact]
    public void 保存できなくても_変更は効き_保存できなかったことが分かる()
    {
        using var directory = new TemporaryStore();
        // 保存先と同じ名前のフォルダがあると、ファイルを置けない。
        Directory.CreateDirectory(PathIn(directory));
        var store = new SettingsStore(PathIn(directory));

        var saved = store.Update(settings => settings with { AppFolders = [new(@"C:\Tools", false)] });

        Assert.False(saved);
        Assert.Single(store.Current.AppFolders);
    }
}
