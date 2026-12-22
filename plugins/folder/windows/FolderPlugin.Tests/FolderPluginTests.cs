using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sode.Plugin;

namespace Sode.Plugins.Tests;

public class FolderPluginTests
{
    [Fact]
    public void 始めると_登録したフォルダが_登録した順に候補になる()
    {
        using var first = new TemporaryFolder();
        using var second = new TemporaryFolder();
        var host = new FakeHost();

        new FolderPlugin([first.FullPath, second.FullPath]).Start(host);

        Assert.Equal(new[] { first.FullPath, second.FullPath }, host.Items.Select(item => item.Id));
        var item = host.Items[0];
        Assert.Equal(Path.GetFileName(first.FullPath), item.Name);
        Assert.Equal(new[] { Path.GetFileName(first.FullPath) }, item.OtherNames);
        Assert.Equal("フォルダ", item.Detail);
        Assert.Equal(new PluginIcon.Folder(first.FullPath), item.Icon);
    }

    [Fact]
    public void ドライブの直下も候補になる()
    {
        var host = new FakeHost();

        new FolderPlugin([@"C:\"]).Start(host);

        var item = Assert.Single(host.Items);
        Assert.NotEmpty(item.Name);
        Assert.Empty(item.OtherNames);
    }

    [Fact]
    public void 登録を変えると_候補が渡し直される()
    {
        using var folder = new TemporaryFolder();
        var host = new FakeHost();
        var plugin = new FolderPlugin([]);
        plugin.Start(host);
        Assert.Empty(host.Items);

        plugin.Folders!.Add(folder.FullPath);
        Assert.Equal(folder.FullPath, Assert.Single(host.Items).Id);

        plugin.Folders.Remove(folder.FullPath);
        Assert.Empty(host.Items);
    }

    [Fact]
    public async Task 無いフォルダを実行すると_理由を返す()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"sode-{Guid.NewGuid()}");

        var error = await Assert.ThrowsAsync<PluginFailureException>(
            () => new FolderPlugin([]).RunAsync(
                new PluginItem(missing, "資料", [], null, new PluginIcon.Folder(missing))));

        Assert.Equal("「資料」を開けませんでした", error.Message);
        Assert.Contains(missing, error.Reason);
        Assert.Contains("見つかりません", error.Reason);
    }

    [Fact]
    public void 設定の欄では_無いフォルダにだけ_その旨が出る()
    {
        using var folder = new TemporaryFolder();
        var shown = StaThread.Run(() =>
        {
            var plugin = new FolderPlugin([folder.FullPath, Path.Combine(folder.FullPath, "missing")]);
            plugin.Start(new FakeHost());

            var view = plugin.MakeSettingsView();
            Assert.NotNull(view);
            RunMessageLoop(TimeSpan.FromSeconds(2));

            return Texts(view).Count(text => text.Contains("見つかりません"));
        });

        Assert.Equal(1, shown);
    }

    private static void RunMessageLoop(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();

        Dispatcher.PushFrame(frame);
    }

    /// <summary>
    /// <paramref name="element"/> の中の、隠されていないテキスト。
    /// </summary>
    private static IEnumerable<string> Texts(DependencyObject element)
    {
        if (element is UIElement { Visibility: not Visibility.Visible })
        {
            return [];
        }

        var own = element is TextBlock block ? new[] { block.Text } : [];

        return own.Concat(
            LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>().SelectMany(Texts));
    }
}
