using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

                var window = new SettingsWindow(
                    new HotKeySetting(settings, _ => null), appFolders, new OpenFolderSetting(settings, []),
                    new StartupSetting(new FakeStartupRegistration(), @"C:\Sode.exe"));
                ShowPane(window, "アプリ");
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

    [Fact]
    public void 開くフォルダのうち_無いものにだけ_その旨が出る()
    {
        var directory = Directory.CreateTempSubdirectory("sode-");
        try
        {
            var shown = StaThread.Run(() =>
            {
                var settings = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
                var openFolders = new OpenFolderSetting(
                    settings, [directory.FullName, Path.Combine(directory.FullName, "missing")]);

                var section = new OpenFolderSection(openFolders);
                RunMessageLoop(TimeSpan.FromSeconds(2));

                return Texts(section).Count(text => text.Contains("見つかりません"));
            });

            Assert.Equal(1, shown);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class FakeStartupRegistration : IStartupRegistration
    {
        public string? Command { get; private set; }

        public byte[]? Approval { get; set; }

        public void Register(string command) => Command = command;

        public void Unregister() => throw new UnauthorizedAccessException("消せない");
    }

    [Fact]
    public void サインイン時の起動の表示は_実際の状態に合う()
    {
        StaThread.Run(() =>
        {
            var registration = new FakeStartupRegistration();
            var section = new StartupSection(new StartupSetting(registration, @"C:\Sode.exe"));
            var checkBox = section.Children.OfType<CheckBox>().Single();
            Assert.False(checkBox.IsChecked);

            Click(checkBox, isChecked: true);
            Assert.True(checkBox.IsChecked);
            Assert.NotNull(registration.Command);

            Click(checkBox, isChecked: false);
            Assert.True(checkBox.IsChecked);
            Assert.Contains(Texts(section), text => text.Contains("消せない"));

            registration.Approval = [3, 0, 0, 0];
            section.Refresh();
            Assert.False(checkBox.IsChecked);
            Assert.False(checkBox.IsEnabled);
            Assert.Contains(Texts(section), text => text.Contains("無効になっている"));

            return true;
        });
    }

    private static void Click(CheckBox checkBox, bool isChecked)
    {
        checkBox.IsChecked = isChecked;
        checkBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void ShowPane(SettingsWindow window, string title)
    {
        var list = Descendants(window).OfType<ListBox>().Single();
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(item => Equals(item.Content, title));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject element) =>
        LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>()
            .SelectMany(child => Descendants(child).Prepend(child));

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
