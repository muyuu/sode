using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sode.Core;
using Sode.Core.Tests;
using Sode.Kit;

namespace Sode.Tests;

public class LauncherWindowTests
{
    private sealed class NoClipboard : IClipboard
    {
        public IReadOnlyCollection<string> Formats => [];

        public string? Text => null;

        public byte[]? ImageData => null;

        public IReadOnlyList<string> FilePaths => [];

        public string? LinkAddress => null;

        public uint? ReadUInt32(string format) => null;

        public bool TrySetText(string text, bool excludedFromHistory = false) => false;

        public bool TrySetImage(byte[] png) => false;

        public bool TrySetFiles(IReadOnlyList<string> paths) => false;
    }

    /// <summary>
    /// 捨てるときに消える保存先の履歴と、その一覧を出したランチャー。
    /// 縮小した画像は、<see cref="FinishLoading"/> を呼ぶまで読めない。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();
        private readonly Queue<Action> _loading = new();
        private readonly LauncherWindow _window;
        private readonly Launcher _launcher;

        public History History { get; }

        public Fixture(Action<History, string> fill)
        {
            History = History.Open(_store.Path);
            fill(History, _store.Directory);

            var thumbnails = new ImageThumbnails<ImageSource>(
                capacity: 10,
                make: id => ImageConversion.Thumbnail(History.ImageData(id), 144, 72),
                runInBackground: (make, finish) => _loading.Enqueue(() => finish(make())));
            _launcher = new Launcher(History, null, null);
            _window = new LauncherWindow(
                _launcher,
                new PluginRegistry(
                    [], _launcher,
                    new PluginPreferences(new SettingsStore(Path.Combine(_store.Directory, "settings.json")))),
                new NoClipboard(), new AppIcons(), thumbnails,
                (_, _) => { });

            _window.ShowLauncher();
            Press(Key.Enter);
            _window.UpdateLayout();
        }

        public void Press(Key key)
        {
            var source = PresentationSource.FromVisual(_window);
            Assert.NotNull(source);

            _window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            });
        }

        public void FinishLoading()
        {
            while (_loading.TryDequeue(out var load))
            {
                load();
            }
        }

        public bool Shows(string text) =>
            Descendants<TextBlock>().Any(
                block => block.Visibility == Visibility.Visible && block.Text.Contains(text));

        public IEnumerable<Image> Pictures => Descendants<Image>();

        private IEnumerable<T> Descendants<T>()
            where T : DependencyObject
        {
            var rest = new Stack<DependencyObject>([_window]);
            while (rest.TryPop(out var element))
            {
                if (element is T match)
                {
                    yield return match;
                }

                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                {
                    rest.Push(VisualTreeHelper.GetChild(element, i));
                }
            }
        }

        public void Dispose()
        {
            _launcher.Dispose();
            History.Dispose();
            _store.Dispose();
        }
    }

    private static void Run(Action test) => StaThread.Run(() =>
    {
        test();
        return true;
    });

    [Fact]
    public void 画像の項目は_大きさが見え_読み終わると縮小した画像が見える() => Run(() =>
    {
        using var fixture = new Fixture((history, _) =>
            history.AddImage(ImageConversionTests.Png(400, 100), DateTime.UtcNow));

        Assert.True(fixture.Shows("400×100"));
        var picture = Assert.Single(fixture.Pictures);
        Assert.Null(picture.Source);

        fixture.FinishLoading();

        Assert.NotNull(picture.Source);
        Assert.Equal(72, picture.Width);
        Assert.Equal(18, picture.Height);
    });

    [Fact]
    public void ファイルの項目は_名前が見え_複数のときは件数が見える() => Run(() =>
    {
        using var fixture = new Fixture((history, _) =>
        {
            history.AddFiles([@"C:\one.txt"], DateTime.UtcNow);
            history.AddFiles([@"C:\a.txt", @"C:\b.txt"], DateTime.UtcNow);
        });

        Assert.True(fixture.Shows("one.txt"));
        Assert.False(fixture.Shows("1 件"));
        Assert.True(fixture.Shows("a.txt、b.txt"));
        Assert.True(fixture.Shows("2 件"));
    });

    [Fact]
    public void 行の左に_確定する数字が_上から順に出る() => Run(() =>
    {
        using var fixture = new Fixture((history, _) =>
        {
            history.Add("a", DateTime.UtcNow);
            history.Add("b", DateTime.UtcNow);
        });

        Assert.True(fixture.Shows("1"));
        Assert.True(fixture.Shows("2"));
        Assert.False(fixture.Shows("3"));
    });

    [Fact]
    public void 無いファイルを確定すると_閉じずに_無いことが出て_選択を動かすと消える() => Run(() =>
    {
        using var fixture = new Fixture((history, directory) =>
        {
            history.Add("text", DateTime.UtcNow);
            history.AddFiles([Path.Combine(directory, "gone.txt")], DateTime.UtcNow);
        });

        fixture.Press(Key.Enter);
        Assert.True(fixture.Shows("「gone.txt」が見つからないため、貼り付けられません"));

        fixture.Press(Key.Down);
        Assert.False(fixture.Shows("貼り付けられません"));
    });
}
