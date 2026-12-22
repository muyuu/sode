using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sode.Plugin;

namespace Sode.Plugins.Tests;

public class AppPluginTests
{
    /// <summary>
    /// <paramref name="isExpected"/> になるまで待つ。アプリは、別のスレッドで探される。
    /// </summary>
    private static async Task WaitUntil(Func<bool> isExpected)
    {
        var watch = Stopwatch.StartNew();
        while (!isExpected() && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(isExpected());
    }

    private static string[] Names(FakeHost host) => [.. host.Items.Select(item => item.Name)];

    [Fact]
    public async Task 始めると_見つかったアプリが候補になり_ランチャーを出すと探し直す()
    {
        IReadOnlyList<InstalledApp> installed = [new("notes", "Notes")];
        var host = new FakeHost();
        var plugin = new AppPlugin(() => installed);

        plugin.Start(host);
        await WaitUntil(() => Names(host) is ["Notes"]);

        installed = [new("notes", "Notes"), new("maps", "Maps")];
        plugin.LauncherWillOpen();
        await WaitUntil(() => Names(host) is ["Maps", "Notes"]);
    }

    [Fact]
    public async Task フォルダの登録を変えると_候補が渡し直される()
    {
        var directory = Directory.CreateTempSubdirectory("sode-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "tool.exe"), []);
            var host = new FakeHost();
            var plugin = new AppPlugin(() => [new("notes", "Notes")]);
            plugin.Start(host);
            await WaitUntil(() => Names(host) is ["Notes"]);

            plugin.Folders!.Add(directory);
            await WaitUntil(() => Names(host) is ["Notes", "tool"]);

            plugin.Folders.Remove(directory);
            await WaitUntil(() => Names(host) is ["Notes"]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task 無いアプリを実行すると_理由を返す()
    {
        var plugin = new AppPlugin(() => []);
        var missing = Path.Combine(Path.GetTempPath(), $"sode-{Guid.NewGuid()}.exe");

        var error = await Assert.ThrowsAsync<PluginFailureException>(
            () => plugin.RunAsync(new PluginItem(missing, "道具", [], null, new PluginIcon.File(missing))));

        Assert.Equal("「道具」を開けませんでした", error.Message);
        Assert.NotEmpty(error.Reason);
    }

    // アプリは、メッセージ ループが始まる前に設定の欄を組み立てる。
    [Fact]
    public void メッセージ_ループの前に組み立てても_読めないフォルダにだけ_その旨が出る()
    {
        var directory = Directory.CreateTempSubdirectory("sode-").FullName;
        try
        {
            var shown = StaThread.Run(() =>
            {
                var plugin = new AppPlugin(() => []);
                plugin.Start(new FakeHost());
                plugin.Folders!.Add(directory);
                plugin.Folders.Add(Path.Combine(directory, "missing"));

                var view = plugin.MakeSettingsView();
                Assert.NotNull(view);
                RunMessageLoop(TimeSpan.FromSeconds(2));

                return Texts(view).Count(text => text.Contains("無いか、読めません"));
            });

            Assert.Equal(1, shown);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
