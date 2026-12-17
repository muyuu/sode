using System.Buffers.Binary;

namespace Sode.Kit.Tests;

public class ImageFormatsTests
{
    [Fact]
    public void PNG_の後ろに付いた余りは_落とす()
    {
        var png = TestImages.Png(3, 2, bodyLength: 5);

        Assert.Equal(png, ImageFormats.TrimPng(png));
        Assert.Equal(png, ImageFormats.TrimPng([.. png, 0, 0, 0]));
    }

    [Fact]
    public void 途中で切れた_PNG_と_PNG_でないデータは_読めない()
    {
        var png = TestImages.Png(3, 2, bodyLength: 5);

        Assert.Null(ImageFormats.TrimPng(png.AsSpan(0, png.Length - 1)));
        Assert.Null(ImageFormats.TrimPng(png.AsSpan(0, 30)));
        Assert.Null(ImageFormats.TrimPng(new byte[100]));
        Assert.Null(ImageFormats.TrimPng([]));
    }

    /// <summary>
    /// ヘッダーと、<paramref name="restLength"/> バイトの続きを持つ DIB。
    /// </summary>
    private static byte[] Dib(
        ushort bitCount, uint compression = 0, uint usedColors = 0, int headerSize = 40, int restLength = 2000)
    {
        var dib = new byte[headerSize + restLength];
        BinaryPrimitives.WriteInt32LittleEndian(dib, headerSize);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(32), usedColors);

        return dib;
    }

    private static uint PixelOffset(byte[] dib)
    {
        var bmp = Assert.IsType<byte[]>(ImageFormats.BmpFromDib(dib));

        Assert.Equal("BM"u8.ToArray(), bmp[..2]);
        Assert.Equal((uint)bmp.Length, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(2)));
        Assert.Equal(dib, bmp[14..]);

        return BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(10));
    }

    [Fact]
    public void DIB_の前にファイルのヘッダーを付け_ピクセルの始まりを_色のマスクと表の後ろにする()
    {
        Assert.Equal(14u + 40, PixelOffset(Dib(bitCount: 32)));
        Assert.Equal(14u + 40 + 12, PixelOffset(Dib(bitCount: 32, compression: 3)));
        Assert.Equal(14u + 124, PixelOffset(Dib(bitCount: 32, compression: 3, headerSize: 124)));
        Assert.Equal(14u + 40 + 256 * 4, PixelOffset(Dib(bitCount: 8)));
        Assert.Equal(14u + 40 + 10 * 4, PixelOffset(Dib(bitCount: 8, usedColors: 10)));
    }

    [Fact]
    public void ピクセルの無い_DIB_や_大きさを偽った_DIB_は_読めない()
    {
        Assert.Null(ImageFormats.BmpFromDib([]));
        Assert.Null(ImageFormats.BmpFromDib(Dib(bitCount: 32, restLength: 0)));
        Assert.Null(ImageFormats.BmpFromDib(Dib(bitCount: 8, usedColors: uint.MaxValue)));
    }

    [Fact]
    public void DIB_は_下の行から並び_行の長さが_4_の倍数になり_透明なところが白になる()
    {
        byte[] pixels =
        [
            1, 2, 3, 255,
            0, 0, 0, 0,
            10, 20, 30, 128,
            4, 5, 6, 255,
        ];

        var dib = ImageFormats.DibOnWhite(pixels, width: 2, height: 2);

        Assert.Equal(
            new byte[]
            {
                137, 147, 157, 4, 5, 6, 0, 0,
                1, 2, 3, 255, 255, 255, 0, 0,
            },
            dib[40..]);
    }
}
