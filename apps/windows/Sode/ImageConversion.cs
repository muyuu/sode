using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 画像の変換と縮小。どのスレッドからも使える。画像として読めないときは、どれも <c>null</c> を返す。
/// </summary>
internal static class ImageConversion
{
    /// <summary>
    /// PNG か BMP のファイルの内容を、PNG にする。もともと PNG なら、そのまま返す。
    /// </summary>
    /// <remarks>
    /// 同じ BMP からは、同じ PNG ができる。BMP の不透明度は捨てる。
    /// </remarks>
    public static byte[]? ToPng(byte[] image) => ImageFormats.IsPng(image) ? image : Convert(() =>
    {
        // BMP の 4 バイト目は、不透明度のことも、使われずに 0 が入っていることもあり、区別できない。
        // 使うと、見えない画像になることがある。
        var opaque = new FormatConvertedBitmap(Decode(image), PixelFormats.Bgr24, null, 0);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(opaque));

        using var png = new MemoryStream();
        encoder.Save(png);
        return png.ToArray();
    });

    /// <summary>
    /// PNG を、クリップボードの DIB（<c>CF_DIB</c>）にする。透明なところは白になる。
    /// </summary>
    public static byte[]? ToDib(byte[] png) => Convert(() =>
    {
        var source = new FormatConvertedBitmap(Decode(png), PixelFormats.Pbgra32, null, 0);
        var stride = checked(source.PixelWidth * 4);

        var pixels = new byte[checked(stride * source.PixelHeight)];
        source.CopyPixels(pixels, stride, 0);

        return ImageFormats.DibOnWhite(pixels, source.PixelWidth, source.PixelHeight);
    });

    /// <summary>
    /// 縦横の比を保って、<paramref name="maxWidth"/>×<paramref name="maxHeight"/> ピクセルに収まる画像にする。
    /// 小さい画像は広げない。
    /// </summary>
    public static ImageSource? Thumbnail(byte[] png, int maxWidth, int maxHeight) => Convert(() =>
    {
        var original = Decode(png);
        var scale = Math.Min(
            1, Math.Min((double)maxWidth / original.PixelWidth, (double)maxHeight / original.PixelHeight));

        var thumbnail = new BitmapImage();
        thumbnail.BeginInit();
        thumbnail.StreamSource = new MemoryStream(png);
        thumbnail.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        thumbnail.CacheOption = BitmapCacheOption.OnLoad;
        thumbnail.DecodePixelWidth = Math.Max(1, (int)Math.Round(original.PixelWidth * scale));
        thumbnail.DecodePixelHeight = Math.Max(1, (int)Math.Round(original.PixelHeight * scale));
        thumbnail.EndInit();

        // 固定しないと、作ったスレッドでしか使えない。
        thumbnail.Freeze();
        return thumbnail;
    });

    // 壊れた色のプロファイルが付いていると、それを読むだけで失敗する。
    private static BitmapFrame Decode(byte[] image) => BitmapDecoder.Create(
        new MemoryStream(image),
        BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
        BitmapCacheOption.None).Frames[0];

    // 他のアプリが作ったデータを読むので、壊れたデータや、大きさを偽ったデータで常駐を終わらせない。
    private static T? Convert<T>(Func<T> convert)
        where T : class
    {
        try
        {
            return convert();
        }
        catch (Exception error) when (error
            is NotSupportedException or FormatException or IOException or ArgumentException
            or InvalidOperationException or OverflowException or ExternalException or OutOfMemoryException)
        {
            Trace.TraceError($"画像を変換できない: {error}");
            return null;
        }
    }
}
