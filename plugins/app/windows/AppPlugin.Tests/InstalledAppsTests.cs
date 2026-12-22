namespace Sode.Plugins.Tests;

public class InstalledAppsTests
{
    private static string[] Names(InstalledApps apps) => [.. apps.Apps.Select(app => app.Name)];

    [Fact]
    public void 作った直後は_空()
    {
        var apps = new InstalledApps(() => [new("notes", "Notes")]);

        Assert.Empty(apps.Apps);
    }

    [Fact]
    public async Task 探し直すと_見つかったアプリが名前の順に並ぶ()
    {
        var apps = new InstalledApps(() => [new("b", "Notes"), new("c", "calendar"), new("a", "Maps")]);

        await apps.RefreshAsync();

        Assert.Equal(new[] { "calendar", "Maps", "Notes" }, Names(apps));
    }

    [Fact]
    public async Task 同じ識別子のアプリは_1_つにまとめ_名前の無いものは入れない()
    {
        var apps = new InstalledApps(
            () => [new("a", "Notes"), new("a", "Notes"), new("b", ""), new("c", " ")]);

        await apps.RefreshAsync();

        Assert.Equal(new[] { "Notes" }, Names(apps));
    }

    [Fact]
    public async Task 識別子の大文字と小文字だけが違うアプリは_1_つにまとめる()
    {
        var apps = new InstalledApps(() => [new(@"C:\Tools\a.lnk", "First"), new(@"c:\tools\A.LNK", "Second")]);

        await apps.RefreshAsync();

        Assert.Equal(new[] { "First" }, Names(apps));
    }

    [Fact]
    public async Task 同じ実行ファイルを引数なしで起動するアプリは_先に見つかった_1_つにまとめる()
    {
        var apps = new InstalledApps(() =>
        [
            new(@"shell:AppsFolder\Editor", "Editor", @"C:\Program Files\Editor\editor.exe"),
            new(@"D:\Tools\editor.lnk", "editor", @"c:\program files\editor\EDITOR.EXE"),
            new(@"C:\Program Files\Editor\editor.exe", "editor", @"C:\Program Files\Editor\editor.exe"),
            new(@"D:\Tools\other.exe", "other", @"D:\Tools\other.exe"),
        ]);

        await apps.RefreshAsync();

        Assert.Equal(new[] { "Editor", "other" }, Names(apps));
    }

    [Fact]
    public async Task 起動するものが分からないアプリは_まとめない()
    {
        var apps = new InstalledApps(() =>
        [
            new(@"shell:AppsFolder\Browser", "Browser", @"C:\Browser\browser.exe"),
            new(@"shell:AppsFolder\Browser.Mail", "Mail"),
            new(@"D:\Tools\profile.lnk", "profile"),
        ]);

        await apps.RefreshAsync();

        Assert.Equal(new[] { "Browser", "Mail", "profile" }, Names(apps));
    }

    [Fact]
    public async Task 探し直すたびに_そのときのアプリに置き換わる()
    {
        IReadOnlyList<InstalledApp> installed = [new("a", "Notes")];
        var apps = new InstalledApps(() => installed);
        await apps.RefreshAsync();

        installed = [new("b", "Maps")];
        await apps.RefreshAsync();

        Assert.Equal(new[] { "Maps" }, Names(apps));
    }

    [Fact]
    public async Task 並ぶアプリが変わったときだけ_知らせる()
    {
        IReadOnlyList<InstalledApp> installed = [new("a", "Notes")];
        var apps = new InstalledApps(() => installed);
        var notified = new List<string[]>();
        apps.Changed += () => notified.Add(Names(apps));

        await apps.RefreshAsync();
        await apps.RefreshAsync();
        installed = [new("a", "Notes"), new("b", "Maps")];
        await apps.RefreshAsync();

        Assert.Equal(new[] { new[] { "Notes" }, new[] { "Maps", "Notes" } }, notified);
    }

    [Fact]
    public async Task ほかの名前を持つアプリでも_同じ一覧なら_知らせない()
    {
        var apps = new InstalledApps(
            () => [new(InstalledApp.StartMenuPrefix + "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "ターミナル")]);
        var notified = 0;
        apps.Changed += () => notified++;

        await apps.RefreshAsync();
        await apps.RefreshAsync();

        Assert.NotEmpty(Assert.Single(apps.Apps).OtherNames);
        Assert.Equal(1, notified);
    }

    [Fact]
    public async Task 探すのに失敗したら_前の一覧のまま残る()
    {
        var fails = false;
        var apps = new InstalledApps(() =>
        {
            if (fails)
            {
                throw new InvalidOperationException("探せない");
            }

            return [new("a", "Notes")];
        });
        await apps.RefreshAsync();

        fails = true;
        await apps.RefreshAsync();

        Assert.Equal(new[] { "Notes" }, Names(apps));
    }

    [Fact]
    public async Task 探している間に探し直しても_もう一度は探さない()
    {
        var scans = 0;
        using var release = new ManualResetEventSlim();
        var apps = new InstalledApps(() =>
        {
            Interlocked.Increment(ref scans);
            release.Wait();

            return [new("a", "Notes")];
        });

        var first = apps.RefreshAsync();
        var second = apps.RefreshAsync();
        apps.Reload();
        release.Set();
        await first;
        await second;

        Assert.Equal(1, scans);
        Assert.Equal(new[] { "Notes" }, Names(apps));
    }
}
