namespace Sode.Plugins.Tests;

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
}
