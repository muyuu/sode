using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class InstalledAppTests
{
    private static InstalledApp StartMenuApp(string appUserModelId, string name, string? target = null) =>
        new(InstalledApp.StartMenuPrefix + appUserModelId, name, target);

    private static readonly InstalledApp[] JapaneseApps =
    [
        StartMenuApp("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "ターミナル"),
        StartMenuApp("Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", "メモ帳"),
        StartMenuApp("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "電卓"),
        StartMenuApp("Microsoft.Windows.Explorer", "エクスプローラー"),
        StartMenuApp(
            @"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe", "コマンド プロンプト",
            @"C:\Windows\System32\cmd.exe"),
    ];

    /// <summary>
    /// <see cref="JapaneseApps"/> を渡したランチャーで、<paramref name="query"/> に一致するアプリの見せる名前。
    /// </summary>
    private static string[] Find(string query)
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        using var launcher = new Launcher(history, null, null);
        launcher.SetApplications([.. JapaneseApps.Select(app => app.ToLauncherApplication())]);

        launcher.SetQuery(query);

        return
        [
            .. launcher.State().Rows.OfType<LauncherRow.Application>().Select(row => row.ApplicationValue.Name),
        ];
    }

    [Theory]
    [InlineData("terminal", "ターミナル")]
    [InlineData("notepad", "メモ帳")]
    [InlineData("calculator", "電卓")]
    [InlineData("explorer", "エクスプローラー")]
    [InlineData("cmd", "コマンド プロンプト")]
    [InlineData("メモ", "メモ帳")]
    public void 日本語の名前のアプリが_英語の名前でも_見せる名前でも見つかる(string query, string expected)
    {
        Assert.Equal(new[] { expected }, Find(query));
    }

    [Fact]
    public void 会社名では_見つからない()
    {
        Assert.Empty(Find("microsoft"));
    }

    [Fact]
    public void 識別子と違う名前のアプリは_表の名前でも見つかる()
    {
        var app = StartMenuApp("Microsoft.WindowsAlarms_8wekyb3d8bbwe!App", "クロック");

        Assert.Equal(new[] { "Clock", "Windows Alarms", "WindowsAlarms" }, app.OtherNames);
    }

    [Fact]
    public void 起動する実行ファイルの名前も_ほかの名前になる()
    {
        var app = StartMenuApp("Vendor.Viewer", "ビューアー", @"C:\Program Files\Vendor\vview.exe");

        Assert.Equal(new[] { "Viewer", "vview" }, app.OtherNames);
    }

    [Fact]
    public void フォルダのショートカットは_起動する実行ファイルの名前でも見つかる()
    {
        var app = new InstalledApp(@"D:\Tools\表計算.lnk", "表計算", @"C:\Program Files\Calc\scalc.exe");

        Assert.Equal(new[] { "scalc" }, app.OtherNames);
    }

    [Fact]
    public void 見せる名前と同じものと_重なるものは_ほかの名前に入らない()
    {
        var app = StartMenuApp("Vendor.Editor", "editor", @"C:\Program Files\Editor\EDITOR.exe");
        var command = StartMenuApp(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe", "Command Prompt", @"C:\Windows\System32\CMD.exe");

        Assert.Empty(app.OtherNames);
        Assert.Equal(new[] { "cmd" }, command.OtherNames);
    }

    [Fact]
    public void 名前を読み取れないアプリは_ほかの名前を持たない()
    {
        Assert.Empty(StartMenuApp("308046B0AF4A39CB", "ブラウザー").OtherNames);
        Assert.Empty(new InstalledApp(@"D:\Tools\メモ.lnk", "メモ").OtherNames);
    }

    [Fact]
    public void ランチャーに渡しても_識別子と見せる名前は変わらない()
    {
        var launched = JapaneseApps[0].ToLauncherApplication();

        Assert.Equal(JapaneseApps[0].Id, launched.Id);
        Assert.Equal("ターミナル", launched.Name);
        Assert.Equal(new[] { "Windows Terminal", "WindowsTerminal" }, launched.OtherNames);
    }
}
