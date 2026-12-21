using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class LauncherConfirmationTests
{
    /// <summary>
    /// 捨てるときに消える保存先の履歴とスニペット、それを使うランチャー。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();

        public FakeClipboard Clipboard { get; } = new();

        public History History { get; }

        public Snippets Snippets { get; }

        public Launcher Launcher { get; }

        /// <summary>
        /// <paramref name="history"/> を先頭から順に追加した履歴で作る。後ろのものほど新しい。
        /// </summary>
        public Fixture(string[]? history = null)
        {
            History = History.Open(_store.Path);
            var texts = history ?? [];
            for (var i = 0; i < texts.Length; i++)
            {
                History.Add(texts[i], DateTime.UnixEpoch.AddSeconds(i));
            }

            Snippets = Snippets.Open(_store.SnippetsPath);
            Launcher = new Launcher(History, Snippets, null);
        }

        /// <summary>
        /// 最初の状態から、<paramref name="keyword"/> で一覧に入り、上から <paramref name="index"/> 番目を確定する。
        /// </summary>
        public LauncherOutcome Confirm(string keyword, uint index = 0)
        {
            Launcher.Open();
            Launcher.SetQuery(keyword);
            Launcher.Confirm();
            Launcher.Select(index);

            return Launcher.Confirm(Clipboard);
        }

        public string CreateFile(string name)
        {
            var path = Path.Combine(_store.Directory, name);
            File.WriteAllText(path, "");
            return path;
        }

        public ulong[] Ids => [.. History.Entries().Select(entry => entry.Id)];

        public string[] Texts => [.. History.Entries().Select(entry => entry.Text)];

        public void Dispose()
        {
            Launcher.Dispose();
            Snippets.Dispose();
            History.Dispose();
            _store.Dispose();
        }
    }

    private static readonly LauncherOutcome Paste =
        new LauncherOutcome.Finished(new LauncherAction.PasteClipboard());

    [Fact]
    public void 履歴の項目を確定すると_クリップボードに入り_先頭に移る()
    {
        using var fixture = new Fixture(history: ["a", "b", "c"]);

        Assert.Equal(Paste, fixture.Confirm("cb", 2));

        Assert.Equal("a", fixture.Clipboard.Text);
        Assert.Equal(new[] { "a", "c", "b" }, fixture.Texts);
    }

    [Fact]
    public void クリップボードに入れられないときは_確定せず_履歴も変わらない()
    {
        using var fixture = new Fixture(history: ["a", "b"]);
        fixture.Clipboard.IsBusy = true;

        Assert.Equal(new LauncherOutcome.Nothing(), fixture.Confirm("cb", 1));

        Assert.Null(fixture.Clipboard.Text);
        Assert.Equal(new[] { "b", "a" }, fixture.Texts);
        Assert.Equal((uint?)1, fixture.Launcher.State().SelectedIndex);
    }

    [Fact]
    public void 画像を確定すると_同じデータの画像がクリップボードに入り_先頭に移る()
    {
        using var fixture = new Fixture();
        var png = TestImages.Png(3, 2);
        fixture.History.AddImage(png, DateTime.UnixEpoch);
        fixture.History.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        var ids = fixture.Ids;

        Assert.Equal(Paste, fixture.Confirm("cb", 1));

        Assert.Equal(png, fixture.Clipboard.ImageData);
        Assert.Equal(new[] { ids[1], ids[0] }, fixture.Ids);
    }

    [Fact]
    public void ファイルを確定すると_ファイルとしてクリップボードに入り_先頭に移る()
    {
        using var fixture = new Fixture();
        string[] paths = [fixture.CreateFile("メモ #1.txt"), fixture.CreateFile("b.txt")];
        fixture.History.AddFiles(paths, DateTime.UnixEpoch);
        fixture.History.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        var ids = fixture.Ids;

        Assert.Equal(Paste, fixture.Confirm("cb", 1));

        Assert.Equal(paths, fixture.Clipboard.FilePaths);
        Assert.Equal(new[] { ids[1], ids[0] }, fixture.Ids);
    }

    [Fact]
    public void 確定で書いた画像とファイルを監視がもう一度入れても_項目は増えず_並びも変わらない()
    {
        using var fixture = new Fixture();
        fixture.History.AddImage(TestImages.Png(3, 2), DateTime.UnixEpoch);
        fixture.History.AddFiles([fixture.CreateFile("a.txt")], DateTime.UnixEpoch.AddSeconds(1));
        var ids = fixture.Ids;

        void ConfirmSecondAndRecord()
        {
            fixture.Confirm("cb", 1);

            using var recorder = new HistoryRecorder(fixture.History, image => image);
            recorder.Record(
                Assert.IsAssignableFrom<CopiedContent>(ClipboardCapture.ContentToRecord(fixture.Clipboard)),
                DateTime.UtcNow);
        }

        ConfirmSecondAndRecord();
        Assert.Equal(new[] { ids[1], ids[0] }, fixture.Ids);

        ConfirmSecondAndRecord();
        Assert.Equal(ids, fixture.Ids);
    }

    [Fact]
    public void 確定したスニペットの本文は_履歴に入らない()
    {
        using var fixture = new Fixture(history: ["h"]);
        fixture.Snippets.Add("a", "2\r\n\t3");

        Assert.Equal(Paste, fixture.Confirm("sp"));

        Assert.Equal("2\r\n\t3", fixture.Clipboard.Text);
        Assert.Null(ClipboardCapture.ContentToRecord(fixture.Clipboard));
        Assert.Equal(new[] { "h" }, fixture.Texts);
    }

    [Fact]
    public void 履歴の項目と式の結果は_履歴に入る内容としてクリップボードに入る()
    {
        using var fixture = new Fixture(history: ["h"]);

        fixture.Confirm("cb");
        Assert.Equal(new CopiedContent.Text("h"), ClipboardCapture.ContentToRecord(fixture.Clipboard));

        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("1000 * 1.2345");
        Assert.Equal(new LauncherOutcome.Finished(null), fixture.Launcher.Confirm(fixture.Clipboard));
        Assert.Equal(new CopiedContent.Text("1234.5"), ClipboardCapture.ContentToRecord(fixture.Clipboard));
    }
}
