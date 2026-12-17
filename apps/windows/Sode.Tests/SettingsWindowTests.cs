using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sode.Kit;

namespace Sode.Tests;

public class SettingsWindowTests
{
    // アプリは、メッセージ ループが始まる前にウインドウを組み立てる。
    [Fact]
    public void メッセージ_ループの前に組み立てても_読めないフォルダにだけ_その旨が出る()
    {
        var directory = Directory.CreateTempSubdirectory("sode-");
        try
        {
            var shown = StaThread.Run(() =>
            {
                var settings = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
                var appFolders = new AppFolderSetting(settings);
                appFolders.Add(directory.FullName);
                appFolders.Add(Path.Combine(directory.FullName, "missing"));

                var window = new SettingsWindow(new HotKeySetting(settings, _ => null), appFolders);
                RunMessageLoop(TimeSpan.FromSeconds(2));

                return Texts(window).Count(text => text.Contains("無いか、読めません"));
            });

            Assert.Equal(1, shown);
        }
        finally
        {
            directory.Delete(recursive: true);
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
        if (element is UIElement { Visibility: not Visibility.Visible } and not Window)
        {
            return [];
        }

        var own = element is TextBlock block ? new[] { block.Text } : [];

        return own.Concat(
            LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>().SelectMany(Texts));
    }
}
