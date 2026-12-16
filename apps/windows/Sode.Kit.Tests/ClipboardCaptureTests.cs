namespace Sode.Kit.Tests;

public class ClipboardCaptureTests
{
    [Fact]
    public void コピーされたテキストを_履歴に入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("a");

        Assert.Equal("a", ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void テキストの無いコピーは_入れない()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy(null, "Bitmap");

        Assert.Null(ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void 空のテキストや_何も無いクリップボードは_入れない()
    {
        var clipboard = new FakeClipboard();
        Assert.Null(ClipboardCapture.TextToRecord(clipboard));

        clipboard.Copy("");

        Assert.Null(ClipboardCapture.TextToRecord(clipboard));
    }

    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing")]
    [InlineData("Clipboard Viewer Ignore")]
    public void 履歴に残さない印の付いたコピーは_入れない(string marker)
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("secret", marker);

        Assert.Null(ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void 履歴に入れてよいかの印は_値が_0_のときだけ_入れない()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("secret");
        clipboard.Attach("CanIncludeInClipboardHistory", 0);
        Assert.Null(ClipboardCapture.TextToRecord(clipboard));

        clipboard.Copy("a");
        clipboard.Attach("CanIncludeInClipboardHistory", 1);
        Assert.Equal("a", ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void クラウドに送らない印だけのコピーは_入れる()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("a");
        clipboard.Attach("CanUploadToCloudClipboard", 0);

        Assert.Equal("a", ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void ファイルのコピーは_テキストが付いていても入れない()
    {
        var clipboard = new FakeClipboard();

        clipboard.Copy("memo.txt", "FileDrop");

        Assert.Null(ClipboardCapture.TextToRecord(clipboard));
    }

    [Fact]
    public void 入れなかったコピーの後のコピーは_入れる()
    {
        var clipboard = new FakeClipboard();
        clipboard.Copy("secret", "ExcludeClipboardContentFromMonitorProcessing");
        Assert.Null(ClipboardCapture.TextToRecord(clipboard));

        clipboard.Copy("a");

        Assert.Equal("a", ClipboardCapture.TextToRecord(clipboard));
    }
}
