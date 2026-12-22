namespace Sode.Core.Tests;

public class LauncherTests
{
    [Fact]
    public void ランチャーで確定した履歴の項目は_書けたと伝えると_共有している履歴の先頭に移る()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        history.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        history.Add("b", DateTime.UnixEpoch.AddSeconds(2));
        using var launcher = new Launcher(history, null, null);

        launcher.SetQuery("cb");
        Assert.IsType<LauncherOutcome.EnteredMode>(launcher.Confirm());
        launcher.SelectNext();

        var write = Assert.IsType<LauncherOutcome.WriteClipboard>(launcher.Confirm());
        Assert.Equal(new ClipboardContent.Text("a", false), write.Content);
        Assert.Equal(new[] { "b", "a" }, history.Entries().Select(entry => entry.Text));

        Assert.Equal(
            new LauncherOutcome.Finished(new LauncherAction.PasteClipboard()),
            launcher.CompleteConfirmation(true));
        Assert.Equal(new[] { "a", "b" }, history.Entries().Select(entry => entry.Text));
    }

    [Fact]
    public void ランチャーは_プラグインの候補を並べ_確定するとそのプラグインに実行させることになる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        using var appUsage = AppUsage.Open(store.AppUsagePath);
        using var launcher = new Launcher(history, null, appUsage);
        var downloads = new LauncherItem(
            @"C:\Users\someone\Downloads", "ダウンロード", ["Downloads"], "フォルダ",
            new LauncherIcon.Folder(@"C:\Users\someone\Downloads"));

        launcher.SetItems("folder", [downloads]);
        launcher.SetQuery("downl");

        var state = launcher.State();
        Assert.Equal((uint?)0, state.SelectedIndex);
        var row = Assert.IsType<LauncherRow.Item>(Assert.Single(state.Rows));
        Assert.Equal("folder", row.PluginId);
        Assert.Equal(downloads.Id, row.ItemValue.Id);
        Assert.Equal(downloads.Icon, row.ItemValue.Icon);
        var finished = Assert.IsType<LauncherOutcome.Finished>(launcher.Confirm());
        var run = Assert.IsType<LauncherAction.Run>(finished.Action);
        Assert.Equal("folder", run.PluginId);
        Assert.Equal(downloads.Id, run.Item.Id);
    }

    [Fact]
    public void ランチャーで無いファイルの項目を確定すると_理由が状態に入る()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        var path = Path.Combine(store.Directory, "nothing.txt");
        history.AddFiles([path], DateTime.UtcNow);
        using var launcher = new Launcher(history, null, null);
        launcher.SetQuery("cb");
        launcher.Confirm();

        Assert.IsType<LauncherOutcome.Nothing>(launcher.Confirm());

        var failure = Assert.IsType<LauncherConfirmationFailure.FilesNotFound>(
            launcher.State().ConfirmationFailure);
        Assert.Equal(new[] { path }, failure.Missing);
        Assert.Equal(1u, failure.Total);
    }
}
