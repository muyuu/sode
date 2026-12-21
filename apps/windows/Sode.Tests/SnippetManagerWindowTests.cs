using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Tests;

public class SnippetManagerWindowTests
{
    /// <summary>
    /// 捨てるときに消える保存先のスニペットと、その管理のウインドウ。
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _store = new();

        private readonly SnippetManager _manager;

        public Snippets Store { get; }

        public SnippetManagerWindow Window { get; }

        public Fixture(params (string Name, string Body)[] snippets)
        {
            Store = Snippets.Open(_store.SnippetsPath);
            foreach (var (name, body) in snippets)
            {
                Store.Add(name, body);
            }

            _manager = new SnippetManager(Store);
            Window = new SnippetManagerWindow(_manager);
        }

        public ListBox List => Descendants<ListBox>(Window).Single();

        public string[] Names =>
            [.. List.Items.Cast<ListBoxItem>().Select(item => ((TextBlock)item.Content).Text)];

        public TextBox NameBox => Descendants<TextBox>(Window).Single(box => !box.AcceptsReturn);

        public TextBox BodyBox => Descendants<TextBox>(Window).Single(box => box.AcceptsReturn);

        public bool Shows(string text) =>
            Descendants<TextBlock>(Window).Any(
                block => block.Visibility == Visibility.Visible && block.Text.Contains(text));

        public void Press(string button) =>
            Descendants<Button>(Window).Single(candidate => candidate.Content is string text && text == button)
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        public void Dispose()
        {
            _manager.Dispose();
            Store.Dispose();
            _store.Dispose();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject element)
        where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
        {
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private static void Run(Action test) => StaThread.Run(() =>
    {
        test();
        return true;
    });

    [Fact]
    public void スニペットが無いときは_無いことと追加の仕方が出る() => Run(() =>
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Shows("スニペットはまだありません"));

        fixture.Press("＋");

        Assert.False(fixture.Shows("スニペットはまだありません"));
        Assert.Equal(new[] { "新しいスニペット" }, fixture.Names);
    });

    [Fact]
    public void 入力して保存すると_一覧が並び直り_編集したものが選ばれている() => Run(() =>
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.NameBox.Text = "c";
        fixture.BodyBox.Text = "3\r\n\t4";

        fixture.Press("保存");

        Assert.Equal(new[] { "b", "c" }, fixture.Names);
        Assert.Equal(1, fixture.List.SelectedIndex);
        Assert.Equal("3\r\n\t4", fixture.Store.All()[1].Body);
    });

    [Fact]
    public void 同じ名前のスニペットがあっても_選んだものを編集する() => Run(() =>
    {
        using var fixture = new Fixture(("a", "1"), ("a", "2"));

        fixture.List.SelectedIndex = 1;

        Assert.Equal(1, fixture.List.SelectedIndex);
        Assert.Equal("2", fixture.BodyBox.Text);
    });

    [Fact]
    public void 保存できない変更があるまま別の行を選ぶと_選択が元に戻り_理由が出る() => Run(() =>
    {
        using var fixture = new Fixture(("a", "1"), ("b", "2"));
        fixture.BodyBox.Text = "";

        fixture.List.SelectedIndex = 1;

        Assert.Equal(0, fixture.List.SelectedIndex);
        Assert.Equal("a", fixture.NameBox.Text);
        Assert.Equal("", fixture.BodyBox.Text);
        Assert.True(fixture.Shows("本文を入れてください。"));
    });

    [Fact]
    public void 閉じると_保存してから隠れ_もう一度出せる() => Run(() =>
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Window.ShowInFront();
        fixture.BodyBox.Text = "2";

        fixture.Window.Close();

        Assert.False(fixture.Window.IsVisible);
        Assert.Equal("2", fixture.Store.All()[0].Body);

        fixture.Window.ShowInFront();
        Assert.True(fixture.Window.IsVisible);
    });

    [Fact]
    public void 保存できない変更があるままでは_閉じない() => Run(() =>
    {
        using var fixture = new Fixture(("a", "1"));
        fixture.Window.ShowInFront();
        fixture.NameBox.Text = "";

        fixture.Window.Close();

        Assert.True(fixture.Window.IsVisible);
        Assert.True(fixture.Shows("名前を入れてください。"));
    });
}
