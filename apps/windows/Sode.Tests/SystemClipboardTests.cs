using Sode.Kit;

namespace Sode.Tests;

public class SystemClipboardTests
{
    // 実際のクリップボードを書き換える。元のテキストは、終わったら戻す。
    [Fact]
    public void 履歴に残さない印を付けて書いたテキストは_履歴に入れないものになる() => StaThread.Run(() =>
    {
        var clipboard = new SystemClipboard();
        var original = clipboard.Text;
        try
        {
            Write(clipboard, "a\r\nb", excludedFromHistory: false);
            Assert.Equal("a\r\nb", ClipboardCapture.TextToRecord(clipboard));

            Write(clipboard, "c", excludedFromHistory: true);
            Assert.Equal("c", clipboard.Text);
            Assert.Null(ClipboardCapture.TextToRecord(clipboard));
        }
        finally
        {
            if (original is not null)
            {
                clipboard.TrySetText(original);
            }
        }

        return true;
    });

    // 他のアプリがクリップボードを開いている間は書けない。
    private static void Write(SystemClipboard clipboard, string text, bool excludedFromHistory)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (clipboard.TrySetText(text, excludedFromHistory))
            {
                return;
            }
            Thread.Sleep(100);
        }

        Assert.Fail("クリップボードに書けない");
    }
}
