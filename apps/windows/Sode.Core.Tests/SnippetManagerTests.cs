namespace Sode.Core.Tests;

public class SnippetManagerTests
{
    [Fact]
    public void スニペットの管理で編集して保存すると_共有している保存先に入る()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        var a = snippets.Add("a", "1");
        using var manager = new SnippetManager(snippets);

        Assert.Equal(new SnippetEditing.Existing(a.Id), manager.State().Editing);

        manager.SetBody("2");
        Assert.True(manager.State().HasUnsavedChanges);
        Assert.True(manager.Save());

        Assert.Equal("2", snippets.All().Single().Body);
        Assert.False(manager.State().HasUnsavedChanges);
    }

    [Fact]
    public void スニペットの管理で保存できないときは_理由が状態に入る()
    {
        using var store = new TemporaryStore();
        using var snippets = Snippets.Open(store.SnippetsPath);
        using var manager = new SnippetManager(snippets);

        Assert.True(manager.StartNew());
        manager.SetName("a");

        Assert.False(manager.Save());
        Assert.IsType<SnippetProblem.EmptyBody>(manager.State().Problem);
        Assert.IsType<SnippetEditing.New>(manager.State().Editing);
    }
}
