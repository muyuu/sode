using Sode.Plugin;

namespace Sode.Plugins.Tests;

public class SystemPluginTests
{
    private static IReadOnlyList<PluginItem> Items()
    {
        var host = new FakeHost();
        new SystemPlugin().Start(host);

        return host.Items;
    }

    // 識別子が変わると、前の版で確定した記録が引き継がれない。
    [Fact]
    public void 識別子は_記録に使われているもの()
    {
        Assert.Equal(
            new[] { "sleep", "lock-screen", "log-out", "restart", "shut-down", "toggle-mute" },
            Items().Select(item => item.Id));
    }

    [Theory]
    [InlineData("スリープ", "スリープ")]
    [InlineData("Sleep", "スリープ")]
    [InlineData("画面をロック", "ロック")]
    [InlineData("Lock", "ロック")]
    [InlineData("ログアウト", "サインアウト")]
    [InlineData("Sign Out", "サインアウト")]
    [InlineData("Restart", "再起動")]
    [InlineData("Shutdown", "シャットダウン")]
    [InlineData("Unmute", "ミュートの切り替え")]
    public void 日本語でも英語でも_一致する名前を持つ(string name, string expected)
    {
        var item = Assert.Single(Items(), item => item.OtherNames.Append(item.Name).Contains(name));

        Assert.Equal(expected, item.Name);
    }
}
