using System.ComponentModel;
using Sode.Plugin;

namespace Sode.Plugins.Tests;

public class SystemSettingsPluginTests
{
    private sealed class FakeHost : IPluginHost
    {
        public IReadOnlyList<PluginItem> Items { get; private set; } = [];

        public IPluginSettings Settings => throw new NotSupportedException("設定は無い");

        public void SetItems(IReadOnlyList<PluginItem> items) => Items = items;
    }

    // 日本語の Windows でも、英字の名前で出る項目。
    private static readonly string[] SameInBoth = ["Wi-Fi", "Bluetooth", "VPN", "USB", "Windows Update"];

    private static readonly PluginItem Display =
        new("display", "ディスプレイ", ["Display"], "設定", new PluginIcon.Symbol("\uE713"));

    private static IReadOnlyList<PluginItem> Items()
    {
        var host = new FakeHost();
        new SystemSettingsPlugin().Start(host);

        return host.Items;
    }

    private static IEnumerable<string> NamesOf(PluginItem item) => item.OtherNames.Prepend(item.Name);

    [Fact]
    public void 始めると_設定の項目が_種類の分かる候補になる()
    {
        var item = Assert.Single(Items(), item => item.Id == Display.Id);

        Assert.Equal(Display.Name, item.Name);
        Assert.Equal(Display.OtherNames, item.OtherNames);
        Assert.All(Items(), item =>
        {
            Assert.Equal(Display.Detail, item.Detail);
            Assert.Equal(Display.Icon, item.Icon);
        });
    }

    // 重なると、開いた記録が混ざる。
    [Fact]
    public void 設定の項目の識別子は_重ならない()
    {
        var ids = Items().Select(item => item.Id).ToList();

        Assert.Equal(ids.Distinct(), ids);
    }

    [Fact]
    public void 設定の項目は_日本語でも英語でも一致する名前を持つ()
    {
        Assert.All(Items(), item =>
        {
            Assert.Contains(NamesOf(item), name => name.All(char.IsAscii));
            Assert.True(
                SameInBoth.Contains(item.Name) || NamesOf(item).Any(name => !name.All(char.IsAscii)), item.Id);
        });
    }

    // 入っていると、設定アプリを探したときに、すべての項目が並ぶ。
    [Theory]
    [InlineData("設定")]
    [InlineData("settings")]
    [InlineData("preferences")]
    [InlineData("prefs")]
    public void 設定アプリの呼び名は_設定の項目の名前に入っていない(string word)
    {
        Assert.All(
            Items().SelectMany(NamesOf),
            name => Assert.DoesNotContain(word, name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task 確定した項目の_URI_を開く()
    {
        var opened = new List<string>();
        var plugin = new SystemSettingsPlugin(opened.Add);

        await plugin.RunAsync(Display);

        Assert.Equal(new[] { "ms-settings:display" }, opened);
    }

    [Fact]
    public async Task 開けないときは_項目の名前と理由を返す()
    {
        var plugin = new SystemSettingsPlugin(_ => throw new Win32Exception(5, "アクセスが拒否されました。"));

        var failure = await Assert.ThrowsAsync<PluginFailureException>(() => plugin.RunAsync(Display));

        Assert.Equal("「ディスプレイ」を開けませんでした", failure.Message);
        Assert.Equal("アクセスが拒否されました。", failure.Reason);
    }
}
