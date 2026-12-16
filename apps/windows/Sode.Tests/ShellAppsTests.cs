namespace Sode.Tests;

public class ShellAppsTests
{
    [Fact]
    public void スタートメニューのアプリを_識別子と名前つきで列挙できる()
    {
        var apps = StaThread.Run(ShellApps.Scan);

        Assert.NotEmpty(apps);
        Assert.All(apps, app => Assert.False(string.IsNullOrEmpty(app.Id)));
        Assert.Contains(apps, app => app.Name.Length > 0);
    }

    [Fact]
    public void 列挙したアプリのアイコンを_ほかのスレッドで使える画像として読める()
    {
        var apps = StaThread.Run(ShellApps.Scan);

        var icons = apps.Take(20).Select(app => StaThread.Run(() => ShellApps.LoadIcon(app, 48))).ToList();

        var loaded = icons.Where(icon => icon is not null).ToList();
        Assert.NotEmpty(loaded);
        Assert.All(loaded, icon => Assert.True(icon!.IsFrozen));
        Assert.All(loaded, icon => Assert.True(icon!.Width > 0));
    }

    [Fact]
    public void 無いアプリのアイコンは_得られない()
    {
        var icon = StaThread.Run(() => ShellApps.LoadIcon(new("sode.tests.no-such-app", "none"), 48));

        Assert.Null(icon);
    }
}
