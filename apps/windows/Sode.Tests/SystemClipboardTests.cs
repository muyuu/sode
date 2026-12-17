using System.IO;
using System.Text;
using System.Windows;
using Sode.Kit;

namespace Sode.Tests;

/// <remarks>
/// 実際のクリップボードを書き換える。元のテキストは、終わったら戻す。
/// 1 つのクラスのテストは並んで動かないので、クリップボードを使うテストは、このクラスに集める。
/// </remarks>
public class SystemClipboardTests
{
    private static void Run(Action<SystemClipboard> test) => StaThread.Run(() =>
    {
        var clipboard = new SystemClipboard();
        var original = clipboard.Text;
        try
        {
            test(clipboard);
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
    private static void Retry(Func<bool> write)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (write())
            {
                return;
            }
            Thread.Sleep(100);
        }

        Assert.Fail("クリップボードに書けない");
    }

    /// <summary>
    /// 他のアプリが <paramref name="data"/> をコピーしたことにする。
    /// </summary>
    private static void Copy(DataObject data) => Retry(() =>
    {
        try
        {
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    });

    [Fact]
    public void 履歴に残さない印を付けて書いたテキストは_履歴に入れないものになる() => Run(clipboard =>
    {
        Retry(() => clipboard.TrySetText("a\r\nb"));
        Assert.Equal(new CopiedContent.Text("a\r\nb"), ClipboardCapture.ContentToRecord(clipboard));

        Retry(() => clipboard.TrySetText("c", excludedFromHistory: true));
        Assert.Equal("c", clipboard.Text);
        Assert.Null(ClipboardCapture.ContentToRecord(clipboard));
    });

    [Fact]
    public void 書いた画像は_同じデータで読め_PNG_を読まないアプリにも渡る() => Run(clipboard =>
    {
        var png = ImageConversionTests.Png(3, 2);

        Retry(() => clipboard.TrySetImage(png));

        var content = Assert.IsType<CopiedContent.Image>(ClipboardCapture.ContentToRecord(clipboard));
        Assert.Equal(png, content.Data);

        var bitmap = Clipboard.GetImage();
        Assert.NotNull(bitmap);
        Assert.Equal(3, bitmap.PixelWidth);
        Assert.Equal(2, bitmap.PixelHeight);
    });

    [Fact]
    public void PNG_の無い画像のコピーも_画像として読める() => Run(clipboard =>
    {
        byte[] pixels = [1, 2, 3, 255, 10, 20, 30, 255];
        var dib = Assert.IsType<byte[]>(ImageConversion.ToDib(ImageConversionTests.Png(2, 1, pixels)));
        var data = new DataObject();
        data.SetData(DataFormats.Dib, new MemoryStream(dib));

        Copy(data);

        var content = Assert.IsType<CopiedContent.Image>(ClipboardCapture.ContentToRecord(clipboard));
        var png = Assert.IsType<byte[]>(ImageConversion.ToPng(content.Data));
        Assert.Equal(pixels, ImageConversionTests.Pixels(png));
    });

    [Fact]
    public void ビットマップだけのコピーも_画像として読める() => Run(clipboard =>
    {
        byte[] pixels = [1, 2, 3, 255, 10, 20, 30, 255];
        var data = new DataObject();
        data.SetImage(System.Windows.Media.Imaging.BitmapFrame.Create(
            new MemoryStream(ImageConversionTests.Png(2, 1, pixels))));

        Copy(data);

        var content = Assert.IsType<CopiedContent.Image>(ClipboardCapture.ContentToRecord(clipboard));
        var png = Assert.IsType<byte[]>(ImageConversion.ToPng(content.Data));
        Assert.Equal(pixels, ImageConversionTests.Pixels(png));
    });

    [Theory]
    [InlineData("https://example.com/a.png\0")]
    [InlineData("題\nhttps://example.com/a.png\0")]
    public void リンクとアドレスのテキストが付いた画像は_画像として読める(string link) => Run(clipboard =>
    {
        var data = new DataObject();
        data.SetText("https://example.com/a.png", TextDataFormat.UnicodeText);
        data.SetData("UniformResourceLocatorW", new MemoryStream(Encoding.Unicode.GetBytes(link)));
        data.SetData("PNG", new MemoryStream(ImageConversionTests.Png(3, 2)));

        Copy(data);

        Assert.IsType<CopiedContent.Image>(ClipboardCapture.ContentToRecord(clipboard));
    });

    [Fact]
    public void 書いたファイルは_同じパスで読める() => Run(clipboard =>
    {
        // 濁点を分けた名前も、Windows では別のファイルなので、そのまま戻らないといけない。
        string[] paths = [@"C:\メモ #1%20.txt", "C:\\か\u3099.png", @"\\server\share\folder"];

        Retry(() => clipboard.TrySetFiles(paths));

        var content = Assert.IsType<CopiedContent.Files>(ClipboardCapture.ContentToRecord(clipboard));
        Assert.Equal(paths, content.Paths);
        Assert.Equal((uint)DragDropEffects.Copy, clipboard.ReadUInt32("Preferred DropEffect"));
    });
}
