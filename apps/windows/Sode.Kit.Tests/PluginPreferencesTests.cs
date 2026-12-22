using Sode.Core.Tests;
using Sode.Plugin;

namespace Sode.Kit.Tests;

public class PluginPreferencesTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _directory = new();

        public string SettingsPath => Path.Combine(_directory.Directory, "settings.json");

        public Fixture(string? content = null)
        {
            if (content is not null)
            {
                File.WriteAllText(SettingsPath, content);
            }
        }

        /// <summary>ファイルから読み直した、<paramref name="pluginId"/> の設定。</summary>
        public IPluginSettings Open(string pluginId) =>
            new PluginPreferences(new SettingsStore(SettingsPath)).SettingsOf(pluginId);

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    private static T? Load<T>(IPluginSettings settings, string key)
        where T : class => settings.TryLoad<T>(key, out var value) ? value : null;

    [Fact]
    public void 保存した値は_作り直しても読める()
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Open("app").Save("key", new[] { @"C:\道具", "b" }));

        Assert.Equal(new[] { @"C:\道具", "b" }, Load<string[]>(fixture.Open("app"), "key"));
    }

    [Fact]
    public void 同じキーでも_プラグインごとに別の値になる()
    {
        using var fixture = new Fixture();
        var preferences = new PluginPreferences(new SettingsStore(fixture.SettingsPath));

        preferences.SettingsOf("app").Save("key", "1");
        preferences.SettingsOf("folder").Save("key", "2");

        Assert.Equal("1", Load<string>(fixture.Open("app"), "key"));
        Assert.Equal("2", Load<string>(fixture.Open("folder"), "key"));
    }

    [Fact]
    public void 保存していない値と_読めない値は_無いものとして扱う()
    {
        using var fixture = new Fixture("""{ "plugins": { "app": { "number": 1, "nothing": null }, "folder": 1 } }""");

        Assert.False(fixture.Open("app").TryLoad<string[]>("missing", out _));
        Assert.False(fixture.Open("app").TryLoad<string[]>("number", out _));
        Assert.False(fixture.Open("app").TryLoad<string[]>("nothing", out _));
        Assert.False(fixture.Open("folder").TryLoad<string[]>("key", out _));
        Assert.True(fixture.Open("app").TryLoad<int>("number", out var number));
        Assert.Equal(1, number);
    }

    [Fact]
    public void JSON_にできない値は_保存せず_前の値が残る()
    {
        using var fixture = new Fixture();
        var settings = fixture.Open("app");
        settings.Save("key", 1.5);

        Assert.False(settings.Save("key", double.PositiveInfinity));

        Assert.True(settings.TryLoad<double>("key", out var value));
        Assert.Equal(1.5, value);
    }

    [Fact]
    public void 知らないプラグインの設定は_保存しても消えない()
    {
        using var fixture = new Fixture("""{ "plugins": { "future": { "key": ["a"] } } }""");

        fixture.Open("app").Save("key", "1");

        Assert.Equal(new[] { "a" }, Load<string[]>(fixture.Open("future"), "key"));
    }

    [Fact]
    public void 前の版のフォルダの登録が_引き継がれ_元の値も残る()
    {
        using var fixture = new Fixture(
            """
            {
              "appFolders": [{ "path": "C:\\Tools", "includesSubfolders": true }],
              "openFolders": []
            }
            """);

        var folder = Assert.Single(Load<AppFolderShape[]>(fixture.Open("app"), "folders")!);

        Assert.Equal(new AppFolderShape(@"C:\Tools", true), folder);
        Assert.Empty(Load<string[]>(fixture.Open("folder"), "folders")!);
        Assert.Equal(1, new SettingsStore(fixture.SettingsPath).Current.Unknown["appFolders"].GetArrayLength());
    }

    private sealed record AppFolderShape(string Path, bool IncludesSubfolders);

    [Fact]
    public void 引き継いだ後に変えた登録は_作り直しても_前の版の登録に戻らない()
    {
        using var fixture = new Fixture("""{ "openFolders": ["C:\\Tools"] }""");

        fixture.Open("folder").Save("folders", Array.Empty<string>());

        Assert.Empty(Load<string[]>(fixture.Open("folder"), "folders")!);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "openFolders": null }""")]
    [InlineData("""{ "openFolders": "C:\\Tools" }""")]
    public void 前の版の登録が無いか読めないときは_何も引き継がない(string content)
    {
        using var fixture = new Fixture(content);

        Assert.False(fixture.Open("folder").TryLoad<string[]>("folders", out _));
    }
}
