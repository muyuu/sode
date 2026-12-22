using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sode.Kit;
using Sode.Plugin;

namespace Sode.Tests;

public class SettingsWindowTests
{
    private sealed class FakePlugin(string title, UIElement? view) : IPlugin
    {
        public string Id => title;

        public string Title => title;

        public void Start(IPluginHost host)
        {
        }

        public Task RunAsync(PluginItem item) => Task.CompletedTask;

        public UIElement? MakeSettingsView() => view;
    }

    private static SettingsWindow Open(string directory, params IPlugin[] plugins) => new(
        new HotKeySetting(new SettingsStore(Path.Combine(directory, "settings.json")), _ => null),
        new StartupSetting(new FakeStartupRegistration(), @"C:\Sode.exe"), plugins, "1.2.3（ローカル a1b2c3d）");

    private static string[] Panes(SettingsWindow window) =>
    [
        .. Descendants(window).OfType<ListBox>().Single().Items.OfType<ListBoxItem>()
            .Select(item => $"{(item.IsEnabled ? "" : "# ")}{item.Content}"),
    ];

    [Fact]
    public void 一覧には_一般と_見出しの下に設定のあるプラグインが並び_選んだものだけが見える()
    {
        var directory = Directory.CreateTempSubdirectory("sode-");
        try
        {
            StaThread.Run(() =>
            {
                var one = new TextBlock();
                var two = new TextBlock();
                var window = Open(
                    directory.FullName, new FakePlugin("一つ目", one), new FakePlugin("設定なし", null),
                    new FakePlugin("二つ目", two));

                Assert.Equal(new[] { "一般", "# プラグイン", "一つ目", "二つ目" }, Panes(window));
                Assert.False(IsShown(one));
                Assert.False(IsShown(two));

                ShowPane(window, "二つ目");
                Assert.False(IsShown(one));
                Assert.True(IsShown(two));

                return true;
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void 設定のあるプラグインが無ければ_見出しも出ない()
    {
        var directory = Directory.CreateTempSubdirectory("sode-");
        try
        {
            Assert.Equal(
                new[] { "一般" },
                StaThread.Run(() => Panes(Open(directory.FullName, new FakePlugin("設定なし", null)))));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void 版は_どの項目を選んでも_コピーできる文字で出る()
    {
        var directory = Directory.CreateTempSubdirectory("sode-");
        try
        {
            StaThread.Run(() =>
            {
                var window = Open(directory.FullName, new FakePlugin("一つ目", new TextBlock()));
                var version = Descendants(window).OfType<TextBox>()
                    .Single(text => text.Text == "1.2.3（ローカル a1b2c3d）");
                Assert.True(version.IsReadOnly);
                Assert.True(IsShown(version));

                ShowPane(window, "一つ目");
                Assert.True(IsShown(version));

                return true;
            });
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

    /// <summary>
    /// <paramref name="element"/> と、それを含むものが、どれも隠されていないか。
    /// </summary>
    /// <remarks>
    /// ウインドウを出さずに確かめるので、<see cref="UIElement.IsVisible"/> は使えない。
    /// </remarks>
    private static bool IsShown(DependencyObject element)
    {
        for (DependencyObject? each = element; each is not null and not Window; each = LogicalTreeHelper.GetParent(each))
        {
            if (each is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject element) =>
        LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>()
            .SelectMany(child => Descendants(child).Prepend(child));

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
