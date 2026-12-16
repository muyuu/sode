namespace Sode.Core.Tests;

public class SnippetsTests
{
    private static void AssertItems<T>(T[] expected, IEnumerable<T> actual) =>
        Assert.Equal(expected, actual.ToArray());

    private static string[] Names(Snippet[] snippets) => [.. snippets.Select(s => s.Name)];

    private static string[] Describe(Snippet[] snippets) =>
        [.. snippets.Select(s => $"{s.Id}|{s.Name}|{s.Body}")];

    [Fact]
    public void 保存先が無いときは_作って_スニペットの無い状態で開く()
    {
        using var store = new TemporaryStore();

        using var snippets = Snippets.Open(store.SnippetsPath);

        Assert.Empty(snippets.All());
        Assert.True(File.Exists(store.SnippetsPath));
    }

    [Fact]
    public void 追加したスニペットを_名前の順に取得できる()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);

        var greeting = snippets.Add(" 挨拶 ", "お世話になっております。\n");
        var address = snippets.Add("Address", "東京都");

        Assert.Equal("挨拶", greeting.Name);
        Assert.Equal("お世話になっております。\n", greeting.Body);
        Assert.NotEqual(greeting.Id, address.Id);
        Assert.Equal(Describe([address, greeting]), Describe(snippets.All()));
    }

    [Fact]
    public void 名前と本文を変えると_識別子を保ったまま並び直る()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        var a = snippets.Add("a", "1");
        var b = snippets.Add("b", "2");

        var updated = snippets.Update(a.Id, "c", "3");

        Assert.Equal(a.Id, updated.Id);
        Assert.Equal("c", updated.Name);
        Assert.Equal("3", updated.Body);
        Assert.Equal(Describe([b, updated]), Describe(snippets.All()));
    }

    [Fact]
    public void スニペットを削除できる()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        var a = snippets.Add("a", "1");
        snippets.Add("b", "2");

        snippets.Remove(a.Id);

        AssertItems(["b"], Names(snippets.All()));
    }

    [Fact]
    public void 検索すると_名前か本文に語を含むスニペットだけを取得できる()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        snippets.Add("住所", "東京都渋谷区");
        snippets.Add("会社の住所", "東京都港区");
        snippets.Add("Git", "git commit --amend");

        AssertItems(["会社の住所", "住所"], Names(snippets.Search("住所")));
        AssertItems(["住所"], Names(snippets.Search("渋谷 住所")));
        AssertItems(["Git"], Names(snippets.Search("AMEND")));
        Assert.Equal(Describe(snippets.All()), Describe(snippets.Search("")));
    }

    [Fact]
    public void スニペットは_開き直しても_識別子を保って残る()
    {
        using var store = new TemporaryStore();
        string[] before;
        using (var snippets = Snippets.Open(store.SnippetsPath))
        {
            snippets.Add("b", "2");
            snippets.Add("a", "1");
            before = Describe(snippets.All());
        }

        using var reopened = Snippets.Open(store.SnippetsPath);

        Assert.Equal(before, Describe(reopened.All()));
    }

    [Fact]
    public void 名前か本文が空のスニペットは_追加も変更もできない()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        var a = snippets.Add("a", "1");

        Assert.Throws<SnippetException.EmptyName>(() => snippets.Add(" ", "本文"));
        Assert.Throws<SnippetException.EmptyBody>(() => snippets.Add("名前", ""));
        Assert.Throws<SnippetException.EmptyName>(() => snippets.Update(a.Id, "", "1"));
        Assert.Throws<SnippetException.EmptyBody>(() => snippets.Update(a.Id, "a", ""));

        Assert.Equal(Describe([a]), Describe(snippets.All()));
    }

    [Fact]
    public void 無いスニペットの変更と削除は_スニペットが無いエラーになる()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        var a = snippets.Add("a", "1");
        snippets.Remove(a.Id);

        Assert.Throws<SnippetException.SnippetNotFound>(() => snippets.Update(a.Id, "a", "1"));
        Assert.Throws<SnippetException.SnippetNotFound>(() => snippets.Remove(a.Id));
    }

    [Fact]
    public void 保存先を読めないときは_保存先を使えないエラーになる()
    {
        using var store = new TemporaryStore();

        var error = Assert.Throws<SnippetException.StorageUnavailable>(
            () => Snippets.Open(store.Directory));

        Assert.NotEmpty(error.message);
    }

    [Fact]
    public void 履歴の保存先は_スニペットとして開けない()
    {
        using var store = new TemporaryStore();
        using (History.Open(store.Path))
        {
        }

        Assert.Throws<SnippetException.StorageCorrupted>(() => Snippets.Open(store.Path));
    }
}
