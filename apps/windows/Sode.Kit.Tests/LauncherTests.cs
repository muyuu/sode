using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class LauncherTests
{
    private sealed class FakeCatalog : IAppCatalog
    {
        public IReadOnlyList<InstalledApp> Apps { get; set; } = [];

        public int ReloadCount { get; private set; }

        public void Reload()
        {
            ReloadCount++;
        }
    }

    private static InstalledApp App(string name) => new($"id:{name}", name);

    /// <summary>
    /// 捨てるときに消える保存先の履歴とスニペット、アプリの一覧を持つランチャー。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();

        public FakeCatalog Catalog { get; } = new();

        public FakeClipboard Clipboard { get; } = new();

        public History History { get; }

        public Snippets Snippets { get; }

        public AppUsage AppUsage { get; }

        public Launcher Launcher { get; }

        /// <summary>
        /// <paramref name="history"/> を先頭から順に追加した履歴で作る。後ろのものほど新しい。
        /// スニペットは、<paramref name="snippets"/> の名前と本文で作る。
        /// </summary>
        public Fixture(
            InstalledApp[]? apps = null, string[]? history = null,
            (string Name, string Body)[]? snippets = null, bool snippetsUnavailable = false,
            bool appUsageUnavailable = false)
        {
            Snippets = Snippets.Open(_store.SnippetsPath);
            foreach (var (name, body) in snippets ?? [])
            {
                Snippets.Add(name, body);
            }

            History = History.Open(_store.Path);
            var texts = history ?? [];
            for (var i = 0; i < texts.Length; i++)
            {
                History.Add(texts[i], DateTime.UnixEpoch.AddSeconds(i));
            }

            AppUsage = AppUsage.Open(_store.AppUsagePath);

            Catalog.Apps = apps ?? [];
            Launcher = new Launcher(
                Catalog, History, snippetsUnavailable ? null : Snippets,
                appUsageUnavailable ? null : AppUsage, Clipboard);
        }

        /// <summary>
        /// 一覧の行を、種類が分かる文字列にしたもの。
        /// </summary>
        public string[] Shown => [.. Launcher.Rows.Select(Describe)];

        public string? Selected =>
            Launcher.SelectedIndex is { } index ? Describe(Launcher.Rows[index]) : null;

        /// <summary>
        /// 最初の状態から、キーワードで履歴の一覧に入る。
        /// </summary>
        public void EnterHistory()
        {
            Launcher.Open();
            Launcher.SetQuery("cb");
            Launcher.Confirm();
        }

        /// <summary>
        /// 最初の状態から、キーワードでスニペットの一覧に入る。
        /// </summary>
        public void EnterSnippets()
        {
            Launcher.Open();
            Launcher.SetQuery("sp");
            Launcher.Confirm();
        }

        /// <summary>
        /// 履歴の保存先と一緒に消えるフォルダの中の、<paramref name="name"/> のパス。ファイルは作らない。
        /// </summary>
        public string PathOf(string name) => Path.Combine(_store.Directory, name);

        public string CreateFile(string name)
        {
            File.WriteAllText(PathOf(name), "");
            return PathOf(name);
        }

        public void Dispose()
        {
            AppUsage.Dispose();
            Snippets.Dispose();
            History.Dispose();
            _store.Dispose();
        }

        private static string Describe(LauncherRow row) => row switch
        {
            LauncherRow.Keyword keyword => $"keyword:{keyword.Value.Word}",
            LauncherRow.App app => $"app:{app.Value.Name}",
            LauncherRow.HistoryEntry entry => DescribeEntry(entry.Value),
            LauncherRow.SnippetEntry snippet => $"snippet:{snippet.Value.Name}",
            LauncherRow.OpenSnippetManager => "openSnippetManager",
            LauncherRow.CalculationResult result => $"calculation:{result.Value.Value}",
            LauncherRow.CalculationFailure failure => $"calculationFailure:{failure.Problem}",
            LauncherRow.Command command => $"system:{command.Value.Name()}",
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
    }

    private static string DescribeEntry(Entry entry) => entry.Content switch
    {
        Content.Text text => $"entry:{text.TextValue}",
        Content.Image image => $"image:{image.Width}x{image.Height}",
        Content.Files files => $"files:{string.Join(",", files.Paths)}",
        _ => throw new ArgumentOutOfRangeException(nameof(entry)),
    };

    private static string[] Contents(History history) => [.. history.Entries().Select(DescribeEntry)];

    private static void AssertShown(Fixture fixture, params string[] expected) =>
        Assert.Equal(expected, fixture.Shown);

    private static readonly LauncherOutcome Nothing = new LauncherOutcome.Nothing();
    private static readonly LauncherOutcome EnteredMode = new LauncherOutcome.EnteredMode();

    private static LauncherOutcome Finished(LauncherAction? action) =>
        new LauncherOutcome.Finished(action);

    // 最初の状態

    [Fact]
    public void 開くと_最初の状態で_アプリは並ばず_キーワードが並ぶ()
    {
        using var fixture = new Fixture(apps: [App("Notes")], history: ["a"]);

        fixture.Launcher.Open();

        Assert.Equal(LauncherMode.Root, fixture.Launcher.Mode);
        Assert.Equal("", fixture.Launcher.Query);
        AssertShown(fixture, "keyword:cb", "keyword:sp");
        Assert.Equal("keyword:cb", fixture.Selected);
        Assert.Null(fixture.Launcher.EmptyReason);
    }

    [Fact]
    public void 文字を打つと_アプリが名前で絞られ_先頭が選ばれる()
    {
        using var fixture = new Fixture(apps: [App("Calculator"), App("Calendar"), App("Notes")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("CAL");

        Assert.Equal("CAL", fixture.Launcher.Query);
        AssertShown(fixture, "app:Calculator", "app:Calendar");
        Assert.Equal("app:Calculator", fixture.Selected);
    }

    [Fact]
    public void アプリは_日本語の名前でも絞られる()
    {
        using var fixture = new Fixture(apps: [App("メモ帳"), App("電卓")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("メモ");

        AssertShown(fixture, "app:メモ帳");
    }

    [Fact]
    public void アプリは_一致の強い順に並ぶ()
    {
        using var fixture = new Fixture(
            apps: [App("Console"), App("Visual Studio Code"), App("Xcode")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("code");

        AssertShown(fixture, "app:Visual Studio Code", "app:Xcode");
    }

    [Fact]
    public void 入力を消すと_アプリは並ばず_キーワードに戻る()
    {
        using var fixture = new Fixture(apps: [App("Notes")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("no");

        fixture.Launcher.SetQuery("");

        AssertShown(fixture, "keyword:cb", "keyword:sp");
    }

    [Fact]
    public void 一致するアプリが無いときは_一致が無いことが分かる()
    {
        using var fixture = new Fixture(apps: [App("Notes")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("zzz");

        AssertShown(fixture);
        Assert.Null(fixture.Launcher.SelectedIndex);
        Assert.Equal(LauncherEmptyReason.NoMatch, fixture.Launcher.EmptyReason);
        Assert.Equal(Nothing, fixture.Launcher.Confirm());
    }

    [Fact]
    public void 絞り込みは_そのときのアプリの一覧で行う()
    {
        using var fixture = new Fixture(apps: [App("Notes")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("no");

        fixture.Catalog.Apps = [App("Notes"), App("Notion")];
        fixture.Launcher.SetQuery("not");

        AssertShown(fixture, "app:Notes", "app:Notion");
    }

    [Fact]
    public void 開くたびに_アプリの探し直しを始める()
    {
        using var fixture = new Fixture();
        Assert.Equal(0, fixture.Catalog.ReloadCount);

        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("a");
        fixture.Launcher.Open();

        Assert.Equal(2, fixture.Catalog.ReloadCount);
    }

    [Fact]
    public void 行の選択は_上下で動き_端では止まる()
    {
        using var fixture = new Fixture(apps: [App("Notability"), App("Notes"), App("Notion")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("not");

        fixture.Launcher.SelectPrevious();
        Assert.Equal("app:Notability", fixture.Selected);

        fixture.Launcher.SelectNext();
        fixture.Launcher.SelectNext();
        fixture.Launcher.SelectNext();
        Assert.Equal("app:Notion", fixture.Selected);

        fixture.Launcher.Select(1);
        Assert.Equal("app:Notes", fixture.Selected);

        fixture.Launcher.Select(3);
        fixture.Launcher.Select(-1);
        Assert.Equal("app:Notes", fixture.Selected);
    }

    [Fact]
    public void アプリを確定すると_そのアプリを開くことになる()
    {
        var notes = App("Notes");
        using var fixture = new Fixture(apps: [App("Notability"), notes]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("not");
        fixture.Launcher.SelectNext();

        Assert.Equal(Finished(new LauncherAction.OpenApp(notes)), fixture.Launcher.Confirm());
        Assert.Equal(0, fixture.Clipboard.WriteCount);
    }

    [Fact]
    public void 開いたアプリは_次から上に並ぶ()
    {
        using var fixture = new Fixture(
            apps: [App("Console"), App("Visual Studio Code"), App("Xcode")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("co");
        AssertShown(fixture, "app:Console", "app:Visual Studio Code", "app:Xcode");

        fixture.Launcher.SelectNext();
        fixture.Launcher.Confirm();
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("co");

        AssertShown(fixture, "app:Visual Studio Code", "app:Console", "app:Xcode");
        Assert.Equal("app:Visual Studio Code", fixture.Selected);
    }

    [Fact]
    public void 選んだだけで確定しなければ_並びは変わらない()
    {
        using var fixture = new Fixture(apps: [App("Notes"), App("Notion")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("no");
        fixture.Launcher.SelectNext();

        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("no");

        AssertShown(fixture, "app:Notes", "app:Notion");
    }

    [Fact]
    public void 開いた記録を使えないときも_アプリは名前で並び_開ける()
    {
        var notes = App("Notes");
        using var fixture = new Fixture(
            apps: [App("Keynote"), notes], appUsageUnavailable: true);

        for (var i = 0; i < 2; i++)
        {
            fixture.Launcher.Open();
            fixture.Launcher.SetQuery("no");

            AssertShown(fixture, "app:Notes", "app:Keynote");
            Assert.Equal(Finished(new LauncherAction.OpenApp(notes)), fixture.Launcher.Confirm());
        }
    }

    // OS の操作

    [Fact]
    public void OS_の操作は_名前に一致するとアプリと並ぶ()
    {
        using var fixture = new Fixture(apps: [App("Sleep Cycle"), App("Notes")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("スリ");
        AssertShown(fixture, "system:スリープ");

        fixture.Launcher.SetQuery("sleep");
        AssertShown(fixture, "app:Sleep Cycle", "system:スリープ");
    }

    [Theory]
    [InlineData("再起動", "再起動")]
    [InlineData("restart", "再起動")]
    [InlineData("シャット", "シャットダウン")]
    [InlineData("shut down", "シャットダウン")]
    [InlineData("shutdown", "シャットダウン")]
    [InlineData("サインアウト", "サインアウト")]
    [InlineData("sign out", "サインアウト")]
    [InlineData("ログアウト", "サインアウト")]
    [InlineData("logout", "サインアウト")]
    [InlineData("ロック", "ロック")]
    [InlineData("lock", "ロック")]
    [InlineData("ミュート", "ミュートの切り替え")]
    [InlineData("mute", "ミュートの切り替え")]
    [InlineData("unmute", "ミュートの切り替え")]
    public void OS_の操作は_日本語の名前でも英語の名前でも一致する(string query, string name)
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery(query);

        AssertShown(fixture, $"system:{name}");
    }

    [Fact]
    public void 入力が空のときは_OS_の操作は並ばない()
    {
        using var fixture = new Fixture();

        fixture.Launcher.Open();

        AssertShown(fixture, "keyword:cb", "keyword:sp");
    }

    [Fact]
    public void OS_の操作を確定すると_閉じてその操作を行うことになる()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("sleep");

        Assert.Equal(
            Finished(new LauncherAction.Perform(SystemCommand.Sleep)), fixture.Launcher.Confirm());
        Assert.Equal(0, fixture.Clipboard.WriteCount);
    }

    [Fact]
    public void 確定した_OS_の操作は_次から上に並ぶ()
    {
        using var fixture = new Fixture(apps: [App("Sleep Cycle")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("sl");
        AssertShown(fixture, "app:Sleep Cycle", "system:スリープ");

        fixture.Launcher.SelectNext();
        fixture.Launcher.Confirm();
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("sl");

        AssertShown(fixture, "system:スリープ", "app:Sleep Cycle");
    }

    [Fact]
    public void 開いた記録を使えないときも_OS_の操作は名前で並び_行える()
    {
        using var fixture = new Fixture(appUsageUnavailable: true);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("sleep");

        AssertShown(fixture, "system:スリープ");
        Assert.Equal(
            Finished(new LauncherAction.Perform(SystemCommand.Sleep)), fixture.Launcher.Confirm());
    }

    // キーワード

    [Fact]
    public void キーワードを打つと_キーワードがアプリより上に並ぶ()
    {
        using var fixture = new Fixture(apps: [App("CB Radio")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("cb");
        AssertShown(fixture, "keyword:cb", "app:CB Radio");
        Assert.Equal("keyword:cb", fixture.Selected);

        fixture.Launcher.SetQuery(" CB ");
        AssertShown(fixture, "keyword:cb", "app:CB Radio");
    }

    [Fact]
    public void キーワードの途中までや_続きのある入力では_キーワードは並ばない()
    {
        using var fixture = new Fixture(apps: [App("CB Radio")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("c");
        AssertShown(fixture, "app:CB Radio", "system:ロック");

        fixture.Launcher.SetQuery("cb r");
        AssertShown(fixture, "app:CB Radio");
    }

    [Fact]
    public void キーワードを確定すると_履歴の一覧に切り替わり_入力は空になる()
    {
        using var fixture = new Fixture(apps: [App("Notes")], history: ["a", "b"]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("cb");

        Assert.Equal(EnteredMode, fixture.Launcher.Confirm());

        Assert.Equal(LauncherMode.History, fixture.Launcher.Mode);
        Assert.Equal("", fixture.Launcher.Query);
        AssertShown(fixture, "entry:b", "entry:a");
        Assert.Equal("entry:b", fixture.Selected);
    }

    [Fact]
    public void 何も打たずに並んだキーワードを確定しても_履歴の一覧に切り替わる()
    {
        using var fixture = new Fixture(history: ["a"]);
        fixture.Launcher.Open();

        Assert.Equal(EnteredMode, fixture.Launcher.Confirm());

        Assert.Equal(LauncherMode.History, fixture.Launcher.Mode);
    }

    // 式の計算

    [Fact]
    public void 式を打つと_結果が先頭に並び_アプリがその下に並ぶ()
    {
        using var fixture = new Fixture(apps: [App("1+1 Math"), App("Notes")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("1+1");

        AssertShown(fixture, "calculation:2", "app:1+1 Math");
        Assert.Equal("calculation:2", fixture.Selected);
        Assert.Null(fixture.Launcher.EmptyReason);
    }

    [Fact]
    public void 数だけの入力や_途中の式では_結果は並ばない()
    {
        using var fixture = new Fixture(apps: [App("42 Notes")]);
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("42");
        AssertShown(fixture, "app:42 Notes");

        fixture.Launcher.SetQuery("1 +");
        AssertShown(fixture);
        Assert.Equal(LauncherEmptyReason.NoMatch, fixture.Launcher.EmptyReason);
    }

    [Fact]
    public void 結果を確定すると_桁区切りの無い数がクリップボードに入り_閉じるだけになる()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("1000 * 1.2345");

        Assert.Equal(Finished(null), fixture.Launcher.Confirm());

        Assert.Equal("1234.5", fixture.Clipboard.Text);
    }

    [Fact]
    public void 結果をクリップボードに入れられないときは_確定しない()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("1+1");
        fixture.Clipboard.IsBusy = true;

        Assert.Equal(Nothing, fixture.Launcher.Confirm());

        Assert.Equal("calculation:2", fixture.Selected);
    }

    [Fact]
    public void _0_で割る式は_結果の代わりに_割れないことが並び_確定できない()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("1 / 0");

        AssertShown(fixture, "calculationFailure:DivisionByZero");
        Assert.Null(fixture.Launcher.EmptyReason);
        Assert.Equal(Nothing, fixture.Launcher.Confirm());
        Assert.Equal(0, fixture.Clipboard.WriteCount);
    }

    [Fact]
    public void 扱える範囲を超える式は_結果の代わりに_超えていることが並ぶ()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();

        fixture.Launcher.SetQuery("99999999999999999999 * 99999999999999999999");

        AssertShown(fixture, "calculationFailure:OutOfRange");
        Assert.Equal(Nothing, fixture.Launcher.Confirm());
    }

    [Fact]
    public void 履歴の一覧では_式を計算しない()
    {
        using var fixture = new Fixture(history: ["1+1", "a"]);
        fixture.EnterHistory();

        fixture.Launcher.SetQuery("1+1");

        AssertShown(fixture, "entry:1+1");
    }

    // 履歴の一覧

    [Fact]
    public void 履歴の一覧では_入力で履歴が絞られ_アプリもキーワードも並ばない()
    {
        using var fixture = new Fixture(
            apps: [App("Apple Music")], history: ["apple pie", "banana", "cb", "pineapple"]);
        fixture.EnterHistory();

        fixture.Launcher.SetQuery("APPLE");
        AssertShown(fixture, "entry:pineapple", "entry:apple pie");
        Assert.Equal("entry:pineapple", fixture.Selected);

        fixture.Launcher.SetQuery("cb");
        AssertShown(fixture, "entry:cb");
    }

    [Fact]
    public void 履歴の項目を確定すると_クリップボードに入り_履歴の先頭に移り_貼り付けることになる()
    {
        using var fixture = new Fixture(history: ["a", "b", "c"]);
        fixture.EnterHistory();
        fixture.Launcher.SelectNext();
        fixture.Launcher.SelectNext();

        Assert.Equal(Finished(new LauncherAction.PasteClipboard()), fixture.Launcher.Confirm());

        Assert.Equal("a", fixture.Clipboard.Text);
        Assert.Equal(
            new[] { "entry:a", "entry:c", "entry:b" }, Contents(fixture.History));
    }

    [Fact]
    public void クリップボードに入れられないときは_確定せず_履歴も変わらない()
    {
        using var fixture = new Fixture(history: ["a", "b"]);
        fixture.EnterHistory();
        fixture.Launcher.SelectNext();
        fixture.Clipboard.IsBusy = true;

        Assert.Equal(Nothing, fixture.Launcher.Confirm());

        Assert.Null(fixture.Clipboard.Text);
        Assert.Equal(
            new[] { "entry:b", "entry:a" }, Contents(fixture.History));
        Assert.Equal("entry:a", fixture.Selected);
    }

    [Fact]
    public void 履歴の一覧は_履歴が空のとき_空であることが分かる()
    {
        using var fixture = new Fixture();
        fixture.EnterHistory();

        Assert.Equal(LauncherMode.History, fixture.Launcher.Mode);
        AssertShown(fixture);
        Assert.Equal(LauncherEmptyReason.NoItems, fixture.Launcher.EmptyReason);

        fixture.Launcher.SetQuery("a");
        Assert.Equal(LauncherEmptyReason.NoItems, fixture.Launcher.EmptyReason);
        Assert.Equal(Nothing, fixture.Launcher.Confirm());
    }

    [Fact]
    public void 履歴の検索に一致する項目が無いときは_一致が無いことが分かる()
    {
        using var fixture = new Fixture(history: ["apple"]);
        fixture.EnterHistory();

        fixture.Launcher.SetQuery("cherry");

        AssertShown(fixture);
        Assert.Equal(LauncherEmptyReason.NoMatch, fixture.Launcher.EmptyReason);
    }

    // 履歴の画像とファイル

    [Fact]
    public void 画像を確定すると_同じデータの画像がクリップボードに入り_先頭に移る()
    {
        using var fixture = new Fixture();
        var png = TestImages.Png(3, 2);
        fixture.History.AddImage(png, DateTime.UnixEpoch);
        fixture.History.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        fixture.EnterHistory();
        AssertShown(fixture, "entry:a", "image:3x2");
        fixture.Launcher.SelectNext();

        Assert.Equal(Finished(new LauncherAction.PasteClipboard()), fixture.Launcher.Confirm());

        Assert.Equal(png, fixture.Clipboard.ImageData);
        Assert.Equal(new[] { "image:3x2", "entry:a" }, Contents(fixture.History));
    }

    [Fact]
    public void ファイルを確定すると_ファイルとしてクリップボードに入り_先頭に移る()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.PathOf("folder"));
        string[] paths = [fixture.CreateFile("メモ #1.txt"), fixture.PathOf("folder")];
        fixture.History.AddFiles(paths, DateTime.UnixEpoch);
        fixture.History.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        fixture.EnterHistory();
        fixture.Launcher.SelectNext();

        Assert.Equal(Finished(new LauncherAction.PasteClipboard()), fixture.Launcher.Confirm());

        Assert.Equal(paths, fixture.Clipboard.FilePaths);
        Assert.Equal(new[] { $"files:{string.Join(",", paths)}", "entry:a" }, Contents(fixture.History));
    }

    [Fact]
    public void 確定で書いた画像とファイルを監視がもう一度入れても_項目は増えず_並びも変わらない()
    {
        using var fixture = new Fixture();
        fixture.History.AddImage(TestImages.Png(3, 2), DateTime.UnixEpoch);
        fixture.History.AddFiles([fixture.CreateFile("a.txt")], DateTime.UnixEpoch.AddSeconds(1));
        var ids = fixture.History.Entries().Select(entry => entry.Id).ToArray();

        void ConfirmSecondAndRecord()
        {
            fixture.EnterHistory();
            fixture.Launcher.SelectNext();
            fixture.Launcher.Confirm();

            using var recorder = new HistoryRecorder(fixture.History, image => image);
            recorder.Record(
                Assert.IsAssignableFrom<CopiedContent>(ClipboardCapture.ContentToRecord(fixture.Clipboard)),
                DateTime.UtcNow);
        }

        ConfirmSecondAndRecord();
        Assert.Equal(
            new[] { ids[1], ids[0] }, fixture.History.Entries().Select(entry => entry.Id).ToArray());

        ConfirmSecondAndRecord();
        Assert.Equal(ids, fixture.History.Entries().Select(entry => entry.Id).ToArray());
    }

    [Fact]
    public void 無いファイルがあるときは_一部だけでも確定せず_理由が分かり_何も変わらない()
    {
        using var fixture = new Fixture();
        string[] paths =
        [
            fixture.CreateFile("a.txt"), fixture.PathOf("b.txt"), fixture.PathOf(@"nothing\c.txt"),
        ];
        fixture.History.AddFiles(paths, DateTime.UnixEpoch);
        fixture.History.Add("a", DateTime.UnixEpoch.AddSeconds(1));
        var before = Contents(fixture.History);
        fixture.EnterHistory();
        fixture.Launcher.SelectNext();

        Assert.Equal(Nothing, fixture.Launcher.Confirm());

        var failure = Assert.IsType<LauncherConfirmationFailure.FilesNotFound>(
            fixture.Launcher.ConfirmationFailure);
        Assert.Equal(paths[1..], failure.Missing);
        Assert.Equal(3, failure.Total);
        Assert.Equal(0, fixture.Clipboard.WriteCount);
        Assert.Equal(before, Contents(fixture.History));
        Assert.Equal(LauncherMode.History, fixture.Launcher.Mode);
    }

    [Fact]
    public void 画像のデータを読めないときは_確定せず_理由が分かる()
    {
        using var fixture = new Fixture();
        fixture.History.AddImage(TestImages.Png(3, 2), DateTime.UnixEpoch);
        fixture.EnterHistory();

        fixture.History.Clear();

        Assert.Equal(Nothing, fixture.Launcher.Confirm());
        Assert.IsType<LauncherConfirmationFailure.ImageUnreadable>(fixture.Launcher.ConfirmationFailure);
        Assert.Equal(0, fixture.Clipboard.WriteCount);
    }

    [Fact]
    public void 確定できない理由は_選択か入力を変えるか_出し直すと消える()
    {
        using var fixture = new Fixture();
        fixture.History.Add("a", DateTime.UnixEpoch);
        fixture.History.AddFiles([fixture.PathOf("nothing.txt")], DateTime.UnixEpoch.AddSeconds(1));

        void FailToConfirm()
        {
            fixture.EnterHistory();
            fixture.Launcher.Confirm();
            Assert.NotNull(fixture.Launcher.ConfirmationFailure);
        }

        FailToConfirm();
        fixture.Launcher.SelectNext();
        Assert.Null(fixture.Launcher.ConfirmationFailure);

        FailToConfirm();
        fixture.Launcher.SetQuery("a");
        Assert.Null(fixture.Launcher.ConfirmationFailure);

        FailToConfirm();
        fixture.Launcher.Open();
        Assert.Null(fixture.Launcher.ConfirmationFailure);
    }

    // スニペットの一覧

    [Fact]
    public void sp_を確定すると_スニペットの一覧に切り替わり_名前の順に並ぶ()
    {
        using var fixture = new Fixture(
            apps: [App("Notes")], history: ["h"], snippets: [("b", "2"), ("a", "1")]);
        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("sp");
        Assert.Equal("keyword:sp", fixture.Selected);

        Assert.Equal(EnteredMode, fixture.Launcher.Confirm());

        Assert.Equal(LauncherMode.Snippets, fixture.Launcher.Mode);
        Assert.Equal("", fixture.Launcher.Query);
        AssertShown(fixture, "snippet:a", "snippet:b");
        Assert.Equal("snippet:a", fixture.Selected);
    }

    [Fact]
    public void スニペットの一覧では_名前と本文で絞られる()
    {
        using var fixture = new Fixture(
            snippets: [("住所", "東京都渋谷区"), ("会社の住所", "東京都港区"), ("1+1", "式")]);
        fixture.EnterSnippets();

        fixture.Launcher.SetQuery("住所 渋谷");
        AssertShown(fixture, "snippet:住所");

        fixture.Launcher.SetQuery("1+1");
        AssertShown(fixture, "snippet:1+1");

        fixture.Launcher.SetQuery("大阪");
        AssertShown(fixture);
        Assert.Equal(LauncherEmptyReason.NoMatch, fixture.Launcher.EmptyReason);
    }

    [Fact]
    public void スニペットを確定すると_本文がクリップボードに入り_貼り付けることになる()
    {
        using var fixture = new Fixture(snippets: [("a", "1"), ("b", "2\r\n\t3")]);
        fixture.EnterSnippets();
        fixture.Launcher.SelectNext();

        Assert.Equal(Finished(new LauncherAction.PasteClipboard()), fixture.Launcher.Confirm());

        Assert.Equal("2\r\n\t3", fixture.Clipboard.Text);
    }

    [Fact]
    public void 確定したスニペットの本文は_履歴に入らない()
    {
        using var fixture = new Fixture(history: ["h"], snippets: [("a", "1")]);
        fixture.EnterSnippets();

        fixture.Launcher.Confirm();

        Assert.Null(ClipboardCapture.ContentToRecord(fixture.Clipboard));
        Assert.Equal(new[] { "entry:h" }, Contents(fixture.History));
    }

    [Fact]
    public void 履歴の項目と式の結果は_履歴に入る内容としてクリップボードに入る()
    {
        using var fixture = new Fixture(history: ["h"]);

        fixture.EnterHistory();
        fixture.Launcher.Confirm();
        Assert.Equal(new CopiedContent.Text("h"), ClipboardCapture.ContentToRecord(fixture.Clipboard));

        fixture.Launcher.Open();
        fixture.Launcher.SetQuery("1+1");
        fixture.Launcher.Confirm();
        Assert.Equal(new CopiedContent.Text("2"), ClipboardCapture.ContentToRecord(fixture.Clipboard));
    }

    [Fact]
    public void 本文をクリップボードに入れられないときは_確定しない()
    {
        using var fixture = new Fixture(snippets: [("a", "1")]);
        fixture.EnterSnippets();
        fixture.Clipboard.IsBusy = true;

        Assert.Equal(Nothing, fixture.Launcher.Confirm());

        Assert.Equal("snippet:a", fixture.Selected);
    }

    [Fact]
    public void スニペットが無いときは_管理を開く行だけが並び_確定すると管理を開くことになる()
    {
        using var fixture = new Fixture();
        fixture.EnterSnippets();

        Assert.Equal(LauncherMode.Snippets, fixture.Launcher.Mode);
        AssertShown(fixture, "openSnippetManager");
        Assert.Null(fixture.Launcher.EmptyReason);

        fixture.Launcher.SetQuery("a");
        AssertShown(fixture, "openSnippetManager");

        Assert.Equal(Finished(new LauncherAction.OpenSnippetManager()), fixture.Launcher.Confirm());
        Assert.Equal(0, fixture.Clipboard.WriteCount);
    }

    [Fact]
    public void スニペットを開けなかったときは_使えないことが分かる()
    {
        using var fixture = new Fixture(snippetsUnavailable: true);
        fixture.EnterSnippets();

        Assert.Equal(LauncherMode.Snippets, fixture.Launcher.Mode);
        AssertShown(fixture);
        Assert.Equal(LauncherEmptyReason.Unavailable, fixture.Launcher.EmptyReason);
        Assert.Equal(Nothing, fixture.Launcher.Confirm());
    }

    [Fact]
    public void 入り直したスニペットの一覧には_その間の変更が反映される()
    {
        using var fixture = new Fixture(snippets: [("a", "1")]);
        fixture.EnterSnippets();

        fixture.Snippets.Add("b", "2");
        fixture.EnterSnippets();

        AssertShown(fixture, "snippet:a", "snippet:b");
    }

    [Fact]
    public void スニペットの一覧でも_入力が空のときに戻ると_最初の状態になる()
    {
        using var fixture = new Fixture(snippets: [("a", "1")]);
        fixture.EnterSnippets();

        Assert.True(fixture.Launcher.LeaveMode());

        Assert.Equal(LauncherMode.Root, fixture.Launcher.Mode);
    }

    // 戻る・出し直す

    [Fact]
    public void 履歴の一覧で_入力が空のときに戻ると_最初の状態になる()
    {
        using var fixture = new Fixture(history: ["a"]);
        fixture.EnterHistory();

        Assert.True(fixture.Launcher.LeaveMode());

        Assert.Equal(LauncherMode.Root, fixture.Launcher.Mode);
        Assert.Equal("", fixture.Launcher.Query);
        AssertShown(fixture, "keyword:cb", "keyword:sp");
    }

    [Fact]
    public void 入力が残っている間は_戻らない()
    {
        using var fixture = new Fixture(history: ["a"]);
        fixture.EnterHistory();
        fixture.Launcher.SetQuery("a");

        Assert.False(fixture.Launcher.LeaveMode());

        Assert.Equal(LauncherMode.History, fixture.Launcher.Mode);
        AssertShown(fixture, "entry:a");
    }

    [Fact]
    public void 最初の状態では_戻る先が無い()
    {
        using var fixture = new Fixture();
        fixture.Launcher.Open();

        Assert.False(fixture.Launcher.LeaveMode());
        Assert.Equal(LauncherMode.Root, fixture.Launcher.Mode);
    }

    [Fact]
    public void 出し直すと_最初の状態から始まる()
    {
        using var fixture = new Fixture(history: ["a", "b"]);
        fixture.EnterHistory();
        fixture.Launcher.SetQuery("a");

        fixture.Launcher.Open();

        Assert.Equal(LauncherMode.Root, fixture.Launcher.Mode);
        Assert.Equal("", fixture.Launcher.Query);
        AssertShown(fixture, "keyword:cb", "keyword:sp");
        Assert.Equal("keyword:cb", fixture.Selected);
    }

    [Fact]
    public void 入り直した履歴の一覧には_その間に入った項目も並ぶ()
    {
        using var fixture = new Fixture(history: ["a"]);
        fixture.EnterHistory();

        fixture.History.Add("b", DateTime.UtcNow);
        fixture.EnterHistory();

        AssertShown(fixture, "entry:b", "entry:a");
    }
}
