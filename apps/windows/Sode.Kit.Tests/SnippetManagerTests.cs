using System.Runtime.InteropServices;
using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class SnippetManagerTests
{
    /// <summary>
    /// 捨てるときに消える保存先のスニペットと、その管理の画面の状態。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();

        public Snippets Store { get; }

        public SnippetManager Manager { get; }

        /// <summary>
        /// 名前と本文を先頭から順に追加したスニペットで作る。
        /// </summary>
        public Fixture(params (string Name, string Body)[] snippets)
        {
            Store = Snippets.Open(_store.SnippetsPath);
            foreach (var (name, body) in snippets)
            {
                Store.Add(name, body);
            }

            Manager = new SnippetManager(Store);
        }

        public string[] Names => [.. Manager.Snippets.Select(snippet => snippet.Name)];

        public string[] StoredBodies => [.. Store.All().Select(snippet => snippet.Body)];

        public ulong IdOf(string name) =>
            Manager.Snippets.Single(snippet => snippet.Name == name).Id;

        public SnippetEditing Existing(string name) => new SnippetEditing.Existing(IdOf(name));

        /// <summary>
        /// 保存先の表の名前を変えて、書き込みを失敗させる。<see cref="RepairStorage"/> で元に戻す。
        /// </summary>
        public void BreakStorage() =>
            SystemSqlite.Execute(_store.SnippetsPath, "ALTER TABLE snippets RENAME TO broken");

        public void RepairStorage() =>
            SystemSqlite.Execute(_store.SnippetsPath, "ALTER TABLE broken RENAME TO snippets");

        public void Dispose()
        {
            Store.Dispose();
            _store.Dispose();
        }
    }

    /// <summary>
    /// Windows に入っている SQLite。
    /// </summary>
    private static class SystemSqlite
    {
        public static void Execute(string path, string sql)
        {
            Assert.Equal(0, sqlite3_open(path, out var connection));
            try
            {
                Assert.Equal(0, sqlite3_exec(connection, sql, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
            }
            finally
            {
                sqlite3_close(connection);
            }
        }

        [DllImport("winsqlite3")]
        private static extern int sqlite3_open(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr connection);

        [DllImport("winsqlite3")]
        private static extern int sqlite3_exec(
            IntPtr connection, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr callback,
            IntPtr argument, IntPtr error);

        [DllImport("winsqlite3")]
        private static extern int sqlite3_close(IntPtr connection);
    }

    private static void AssertNames(Fixture fixture, params string[] expected) =>
        Assert.Equal(expected, fixture.Names);

    private static void AssertBodies(Fixture fixture, params string[] expected) =>
        Assert.Equal(expected, fixture.StoredBodies);

    private static readonly SnippetEditing New = new SnippetEditing.New();
    private static readonly SnippetProblem EmptyName = new SnippetProblem.EmptyName();
    private static readonly SnippetProblem EmptyBody = new SnippetProblem.EmptyBody();

    // 一覧と選択

    [Fact]
    public void スニペットが無いときは_何も編集していない()
    {
        using var fixture = new Fixture();

        Assert.Empty(fixture.Manager.Snippets);
        Assert.Null(fixture.Manager.Editing);
        Assert.False(fixture.Manager.HasUnsavedChanges);
    }

    [Fact]
    public void スニペットが名前の順に並び_先頭を編集している()
    {
        using var fixture = new Fixture(("b", "2"), ("a", "1"));

        AssertNames(fixture, "a", "b");
        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);
        Assert.Equal("a", fixture.Manager.Name);
        Assert.Equal("1", fixture.Manager.Body);
        Assert.False(fixture.Manager.HasUnsavedChanges);
    }

    [Fact]
    public void 別のスニペットを選ぶと_その名前と本文を編集する()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2\r\n3"));

        Assert.True(fixture.Manager.Select(fixture.IdOf("b")));

        Assert.Equal(fixture.Existing("b"), fixture.Manager.Editing);
        Assert.Equal("b", fixture.Manager.Name);
        Assert.Equal("2\r\n3", fixture.Manager.Body);
    }

    // 変更と保存

    [Fact]
    public void 名前か本文を書き換えると_未保存の変更がある()
    {
        using var fixture = new Fixture(("a", "1"));

        fixture.Manager.Body = "1 と 2";
        Assert.True(fixture.Manager.HasUnsavedChanges);

        fixture.Manager.Body = "1";
        Assert.False(fixture.Manager.HasUnsavedChanges);

        fixture.Manager.Name = "A";
        Assert.True(fixture.Manager.HasUnsavedChanges);
    }

    [Fact]
    public void 保存すると_スニペットが変わり_並び直り_未保存の変更が無くなる()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        var id = fixture.IdOf("a");
        fixture.Manager.Name = " c ";
        fixture.Manager.Body = "\t3\r\n";

        Assert.True(fixture.Manager.Save());

        AssertBodies(fixture, "2", "\t3\r\n");
        AssertNames(fixture, "b", "c");
        Assert.Equal(new SnippetEditing.Existing(id), fixture.Manager.Editing);
        Assert.Equal("c", fixture.Manager.Name);
        Assert.Equal("\t3\r\n", fixture.Manager.Body);
        Assert.False(fixture.Manager.HasUnsavedChanges);
        Assert.Null(fixture.Manager.Problem);
    }

    [Fact]
    public void 名前か本文が空のままでは保存できず_理由が分かり_入力は残る()
    {
        using var fixture = new Fixture(("a", "1"));

        fixture.Manager.Name = "  ";
        Assert.False(fixture.Manager.Save());
        Assert.Equal(EmptyName, fixture.Manager.Problem);
        Assert.Equal("  ", fixture.Manager.Name);

        fixture.Manager.Name = "b";
        fixture.Manager.Body = "";
        Assert.False(fixture.Manager.Save());
        Assert.Equal(EmptyBody, fixture.Manager.Problem);
        Assert.Equal("b", fixture.Manager.Name);
        Assert.True(fixture.Manager.HasUnsavedChanges);

        AssertBodies(fixture, "1");
    }

    [Fact]
    public void 書き換えると_前に保存できなかった理由は消える()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.Body = "";
        fixture.Manager.Save();

        fixture.Manager.Body = "2";

        Assert.Null(fixture.Manager.Problem);
    }

    [Fact]
    public void 保存に失敗したときは_理由が分かり_入力は残り_直れば保存できる()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.Name = "b";
        fixture.Manager.Body = "2";
        fixture.BreakStorage();

        Assert.False(fixture.Manager.Save());

        Assert.NotEmpty(Assert.IsType<SnippetProblem.Storage>(fixture.Manager.Problem).Message);
        Assert.Equal("b", fixture.Manager.Name);
        Assert.Equal("2", fixture.Manager.Body);
        Assert.True(fixture.Manager.HasUnsavedChanges);
        AssertNames(fixture, "a");

        fixture.RepairStorage();
        Assert.True(fixture.Manager.Save());
        AssertNames(fixture, "b");
        Assert.Null(fixture.Manager.Problem);
    }

    [Fact]
    public void 変更を取り消すと_保存してある名前と本文に戻る()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.Name = "";
        fixture.Manager.Body = "2";
        fixture.Manager.Save();

        fixture.Manager.Revert();

        Assert.Equal("a", fixture.Manager.Name);
        Assert.Equal("1", fixture.Manager.Body);
        Assert.False(fixture.Manager.HasUnsavedChanges);
        Assert.Null(fixture.Manager.Problem);
    }

    // 未保存のまま離れる

    [Fact]
    public void 未保存の変更があるまま別のスニペットを選ぶと_保存してから移る()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.Manager.Body = "1 と 2";

        Assert.True(fixture.Manager.Select(fixture.IdOf("b")));

        AssertBodies(fixture, "1 と 2", "2");
        Assert.Equal("b", fixture.Manager.Name);
        Assert.False(fixture.Manager.HasUnsavedChanges);
    }

    [Fact]
    public void 保存できない変更があるままでは_別のスニペットに移れない()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.Manager.Body = "";

        Assert.False(fixture.Manager.Select(fixture.IdOf("b")));

        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);
        Assert.Equal("", fixture.Manager.Body);
        Assert.Equal(EmptyBody, fixture.Manager.Problem);
    }

    [Fact]
    public void 離れるときは_未保存の変更を保存し_保存できなければ離れられない()
    {
        using var fixture = new Fixture(("a", "1"));

        Assert.True(fixture.Manager.FinishEditing());

        fixture.Manager.Body = "2";
        Assert.True(fixture.Manager.FinishEditing());
        AssertBodies(fixture, "2");

        fixture.Manager.Name = "";
        Assert.False(fixture.Manager.FinishEditing());
        Assert.Equal(EmptyName, fixture.Manager.Problem);
    }

    // 追加

    [Fact]
    public void 追加を始めると_空の名前と本文を編集する()
    {
        using var fixture = new Fixture(("a", "1"));

        Assert.True(fixture.Manager.StartNew());

        Assert.Equal(New, fixture.Manager.Editing);
        Assert.Equal("", fixture.Manager.Name);
        Assert.Equal("", fixture.Manager.Body);
        Assert.False(fixture.Manager.HasUnsavedChanges);
        AssertNames(fixture, "a");
    }

    [Fact]
    public void 追加したものを保存すると_スニペットが増え_それを編集している()
    {
        using var fixture = new Fixture(("b", "2"));
        fixture.Manager.StartNew();
        fixture.Manager.Name = "a";
        fixture.Manager.Body = "1";
        Assert.True(fixture.Manager.HasUnsavedChanges);

        Assert.True(fixture.Manager.Save());

        AssertNames(fixture, "a", "b");
        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);
        Assert.False(fixture.Manager.HasUnsavedChanges);
    }

    [Fact]
    public void 何も書いていない追加は_離れると無かったことになる()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.StartNew();

        Assert.True(fixture.Manager.Select(fixture.IdOf("a")));

        AssertNames(fixture, "a");
        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);
        Assert.Null(fixture.Manager.Problem);
    }

    [Fact]
    public void 何も書いていない追加は_保存できず_理由が分かる()
    {
        using var fixture = new Fixture();
        fixture.Manager.StartNew();

        Assert.False(fixture.Manager.Save());

        Assert.Equal(EmptyName, fixture.Manager.Problem);
        Assert.Equal(New, fixture.Manager.Editing);
    }

    [Fact]
    public void 書きかけの追加があるまま追加を始めると_保存してから次を始める()
    {
        using var fixture = new Fixture();
        fixture.Manager.StartNew();
        fixture.Manager.Name = "a";
        fixture.Manager.Body = "1";

        Assert.True(fixture.Manager.StartNew());

        AssertNames(fixture, "a");
        Assert.Equal(New, fixture.Manager.Editing);
        Assert.Equal("", fixture.Manager.Name);
    }

    [Fact]
    public void 書きかけの追加を取り消すと_追加をやめて_元のスニペットに戻る()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.Manager.Select(fixture.IdOf("b"));
        fixture.Manager.StartNew();
        fixture.Manager.Name = "c";

        fixture.Manager.Revert();

        AssertNames(fixture, "a", "b");
        Assert.Equal(fixture.Existing("b"), fixture.Manager.Editing);
        Assert.Equal("b", fixture.Manager.Name);
        Assert.False(fixture.Manager.HasUnsavedChanges);
    }

    // 削除

    [Fact]
    public void 削除は_確認してから行う()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));

        fixture.Manager.RequestDeletion();
        Assert.Equal("a", fixture.Manager.DeletionCandidate?.Name);
        AssertNames(fixture, "a", "b");

        Assert.True(fixture.Manager.ConfirmDeletion());
        Assert.Null(fixture.Manager.DeletionCandidate);
        AssertBodies(fixture, "2");
        AssertNames(fixture, "b");
    }

    [Fact]
    public void 削除をやめると_何も変わらない()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.Body = "2";
        fixture.Manager.RequestDeletion();

        fixture.Manager.CancelDeletion();

        Assert.Null(fixture.Manager.DeletionCandidate);
        AssertNames(fixture, "a");
        Assert.Equal("2", fixture.Manager.Body);
    }

    [Fact]
    public void 削除すると_次のスニペットを編集し_最後のものを消すと前のものを編集する()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"), ("c", "3"));
        fixture.Manager.Select(fixture.IdOf("b"));

        fixture.Manager.RequestDeletion();
        fixture.Manager.ConfirmDeletion();
        Assert.Equal(fixture.Existing("c"), fixture.Manager.Editing);
        Assert.Equal("c", fixture.Manager.Name);

        fixture.Manager.RequestDeletion();
        fixture.Manager.ConfirmDeletion();
        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);

        fixture.Manager.RequestDeletion();
        fixture.Manager.ConfirmDeletion();
        Assert.Null(fixture.Manager.Editing);
        Assert.Empty(fixture.Manager.Snippets);
    }

    [Fact]
    public void 未保存の変更があっても_削除できる()
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.Manager.Body = "";

        fixture.Manager.RequestDeletion();
        Assert.True(fixture.Manager.ConfirmDeletion());

        AssertNames(fixture, "b");
        Assert.Equal("b", fixture.Manager.Name);
        Assert.False(fixture.Manager.HasUnsavedChanges);
        Assert.Null(fixture.Manager.Problem);
    }

    [Fact]
    public void 書きかけの追加の削除は_確認なしで追加をやめる()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.StartNew();
        fixture.Manager.Name = "b";

        fixture.Manager.RequestDeletion();

        Assert.Null(fixture.Manager.DeletionCandidate);
        Assert.Equal(fixture.Existing("a"), fixture.Manager.Editing);
        AssertNames(fixture, "a");
    }

    [Fact]
    public void 何も編集していないときの削除は_何もしない()
    {
        using var fixture = new Fixture();

        fixture.Manager.RequestDeletion();

        Assert.Null(fixture.Manager.DeletionCandidate);
        Assert.False(fixture.Manager.ConfirmDeletion());
    }

    [Fact]
    public void 削除に失敗したときは_理由が分かり_スニペットも入力も残る()
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Manager.Body = "2";
        fixture.Manager.RequestDeletion();
        fixture.BreakStorage();

        Assert.False(fixture.Manager.ConfirmDeletion());

        Assert.IsType<SnippetProblem.Storage>(fixture.Manager.Problem);
        AssertNames(fixture, "a");
        Assert.Equal("2", fixture.Manager.Body);
        Assert.Null(fixture.Manager.DeletionCandidate);
    }
}
