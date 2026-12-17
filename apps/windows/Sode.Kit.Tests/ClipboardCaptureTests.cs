namespace Sode.Kit.Tests;

public class ClipboardCaptureTests
{
    private static readonly byte[] Image = [1, 2, 3];

    private static void AssertText(string expected, FakeClipboard clipboard) =>
        Assert.Equal(new CopiedContent.Text(expected), ClipboardCapture.ContentToRecord(clipboard));

    private static void AssertImage(byte[] expected, FakeClipboard clipboard) =>
        Assert.Equal(expected, Assert.IsType<CopiedContent.Image>(ClipboardCapture.ContentToRecord(clipboard)).Data);

    private static void AssertFiles(string[] expected, FakeClipboard clipboard) =>
        Assert.Equal(expected, Assert.IsType<CopiedContent.Files>(ClipboardCapture.ContentToRecord(clipboard)).Paths);

    private static void AssertNothing(FakeClipboard clipboard) =>
        Assert.Null(ClipboardCapture.ContentToRecord(clipboard));

    [Fact]
    public void コピーされたテキストを_履歴に入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("a");

        AssertText("a", clipboard);
    }

    [Fact]
    public void テキストも画像もファイルも無いコピーは_入れない()
    {
        var clipboard = new FakeClipboard();
        AssertNothing(clipboard);

        clipboard.Copy(null, "com.example.custom");
        AssertNothing(clipboard);

        clipboard.Copy("");
        AssertNothing(clipboard);
    }

    // 内容の種類

    [Fact]
    public void 画像だけのコピーは_画像として入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyImage(Image);

        AssertImage(Image, clipboard);
    }

    [Fact]
    public void ファイルのコピーは_テキストや画像が付いていても_ファイルとして入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyFiles([@"C:\a.png", @"C:\b.txt"], text: "a.png", image: Image);

        AssertFiles([@"C:\a.png", @"C:\b.txt"], clipboard);
    }

    [Fact]
    public void ファイルのコピーなのにパスを読めないときは_添えられたテキストも入れない()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyFiles([], text: "a.png", image: Image);

        AssertNothing(clipboard);
    }

    [Fact]
    public void テキストと画像の両方を持つコピーは_画像を読まずに_テキストとして入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyImage(Image, text: "1\t2");

        AssertText("1\t2", clipboard);
        Assert.Equal(0, clipboard.ImageReadCount);
    }

    [Fact]
    public void 空のテキストが付いた画像のコピーは_画像として入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyImage(Image, text: "");

        AssertImage(Image, clipboard);
    }

    [Theory]
    [InlineData("https://example.com/a.png", "https://example.com/a.png")]
    [InlineData("https://example.com/あ.png", "https://example.com/%E3%81%82.png")]
    public void リンクのアドレスだけがテキストで付いた画像のコピーは_画像として入れる(string text, string link)
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyImage(Image, text, link);

        AssertImage(Image, clipboard);
    }

    [Fact]
    public void リンクのアドレスと違うテキストが付いた画像のコピーは_テキストとして入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.CopyImage(Image, text: "見出し", link: "https://example.com/");

        AssertText("見出し", clipboard);
    }

    // 履歴に残さない印

    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing")]
    [InlineData("Clipboard Viewer Ignore")]
    public void 履歴に残さない印の付いたコピーは_種類によらず入れない(string marker)
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("secret");
        clipboard.Attach(marker, 0);
        AssertNothing(clipboard);

        clipboard.CopyImage(Image);
        clipboard.Attach(marker, 0);
        AssertNothing(clipboard);

        clipboard.CopyFiles([@"C:\a.txt"]);
        clipboard.Attach(marker, 0);
        AssertNothing(clipboard);
    }

    [Fact]
    public void 履歴に入れてよいかの印は_値が_0_のときだけ_入れない()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("secret");
        clipboard.Attach("CanIncludeInClipboardHistory", 0);
        AssertNothing(clipboard);

        clipboard.CopyImage(Image);
        clipboard.Attach("CanIncludeInClipboardHistory", 0);
        AssertNothing(clipboard);

        clipboard.Copy("a");
        clipboard.Attach("CanIncludeInClipboardHistory", 1);
        AssertText("a", clipboard);
    }

    [Fact]
    public void クラウドに送らない印だけのコピーは_入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("a");
        clipboard.Attach("CanUploadToCloudClipboard", 0);

        AssertText("a", clipboard);
    }

    [Fact]
    public void 入れなかったコピーの後のコピーは_入れる()
    {
        var clipboard = new FakeClipboard();
        clipboard.Copy("secret", "ExcludeClipboardContentFromMonitorProcessing");
        AssertNothing(clipboard);

        clipboard.Copy("a");

        AssertText("a", clipboard);
    }
}
