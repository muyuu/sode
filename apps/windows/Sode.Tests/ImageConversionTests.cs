using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sode.Kit;

namespace Sode.Tests;

public class ImageConversionTests
{
    /// <summary>
    /// 1 ピクセルが 4 バイト（青・緑・赤・不透明度）の <paramref name="pixels"/> を、上の行から並べた PNG。
    /// </summary>
    internal static byte[] Png(int width, int height, byte[] pixels)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(
            BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));

        using var png = new MemoryStream();
        encoder.Save(png);
        return png.ToArray();
    }

    internal static byte[] Png(int width, int height) => Png(width, height, new byte[width * height * 4]);

    /// <summary>
    /// 画像のピクセルを、<see cref="Png(int, int, byte[])"/> に渡すのと同じ並びで読む。
    /// </summary>
    internal static byte[] Pixels(byte[] image)
    {
        var frame = new FormatConvertedBitmap(
            BitmapFrame.Create(new MemoryStream(image)), PixelFormats.Bgra32, null, 0);
        var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
        frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);

        return pixels;
    }

    [Fact]
    public void PNG_は_変えずに返す()
    {
        var png = Png(3, 2);

        Assert.Same(png, ImageConversion.ToPng(png));
    }

    [Fact]
    public void クリップボードの_DIB_にして_PNG_に戻しても_同じ画像で_透明なところは白になる()
    {
        byte[] pixels =
        [
            1, 2, 3, 255, 10, 20, 30, 255, 0, 0, 0, 0,
            200, 100, 50, 255, 7, 8, 9, 255, 40, 50, 60, 255,
        ];

        var dib = Assert.IsType<byte[]>(ImageConversion.ToDib(Png(3, 2, pixels)));
        var bmp = Assert.IsType<byte[]>(ImageFormats.BmpFromDib(dib));
        var png = Assert.IsType<byte[]>(ImageConversion.ToPng(bmp));

        byte[] expected = [.. pixels];
        expected.AsSpan(8, 4).Fill(255);
        Assert.True(ImageFormats.IsPng(png));
        Assert.Equal(expected, Pixels(png));
        Assert.Equal(png, ImageConversion.ToPng(bmp));
    }

    [Fact]
    public void 使われていない_4_バイト目が_0_の_DIB_も_見える画像になる()
    {
        // 1×1 の、32 ビットで圧縮の無い DIB。
        var dib = new byte[44];
        dib[0] = 40;
        dib[4] = 1;
        dib[8] = 1;
        dib[12] = 1;
        dib[14] = 32;
        dib[40] = 1;
        dib[41] = 2;
        dib[42] = 3;

        var png = ImageConversion.ToPng(Assert.IsType<byte[]>(ImageFormats.BmpFromDib(dib)));

        Assert.Equal(new byte[] { 1, 2, 3, 255 }, Pixels(Assert.IsType<byte[]>(png)));
    }

    [Theory]
    [InlineData(400, 100, 144, 36)]
    [InlineData(100, 400, 18, 72)]
    [InlineData(20, 10, 20, 10)]
    [InlineData(2000, 1, 144, 1)]
    public void 縮小した画像は_縦横の比を保って枠に収まり_小さい画像は広げない(
        int width, int height, int expectedWidth, int expectedHeight)
    {
        var thumbnail = Assert.IsAssignableFrom<BitmapSource>(
            ImageConversion.Thumbnail(Png(width, height), 144, 72));

        Assert.Equal(expectedWidth, thumbnail.PixelWidth);
        Assert.Equal(expectedHeight, thumbnail.PixelHeight);
        Assert.True(thumbnail.IsFrozen);
    }

    [Fact]
    public void 画像として読めないデータは_どれも_失敗を値で返す()
    {
        var broken = Png(30, 20)[..40];

        Assert.Null(ImageConversion.ToPng("not an image"u8.ToArray()));
        Assert.Null(ImageConversion.ToDib(broken));
        Assert.Null(ImageConversion.Thumbnail(broken, 144, 72));
    }
}
