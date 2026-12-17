using System.IO;

namespace Sode.Tests;

public class ShellAppsTests
{
    [Fact]
    public void スタートメニューのアプリを_シェルに渡す名前と表示の名前つきで列挙できる()
    {
        var apps = StaThread.Run(ShellApps.Scan);

        Assert.NotEmpty(apps);
        Assert.All(apps, app => Assert.StartsWith(@"shell:AppsFolder\", app.Id));
        Assert.All(apps, app => Assert.True(app.Id.Length > @"shell:AppsFolder\".Length));
        Assert.Contains(apps, app => app.Name.Length > 0);
    }

    [Fact]
    public void 実行ファイルを起動するアプリは_そのフル_パスが分かる()
    {
        var apps = StaThread.Run(ShellApps.Scan);

        var targets = apps.Select(app => app.Target).OfType<string>().ToList();
        Assert.NotEmpty(targets);
        Assert.All(targets, target => Assert.True(Path.IsPathFullyQualified(target), target));
        Assert.Contains(
            targets, target => target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target));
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
    public void ファイルのアイコンも_パスで読める()
    {
        var notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");

        var icon = StaThread.Run(() => ShellApps.LoadIcon(new(notepad, "notepad"), 48));

        Assert.NotNull(icon);
    }

    [Fact]
    public void 無いアプリのアイコンは_得られない()
    {
        var icon = StaThread.Run(() => ShellApps.LoadIcon(new("sode.tests.no-such-app", "none"), 48));

        Assert.Null(icon);
    }
}
