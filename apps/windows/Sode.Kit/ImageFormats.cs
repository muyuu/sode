using System.Buffers.Binary;

namespace Sode.Kit;

/// <summary>
/// クリップボードで受け渡す画像の形式を、ファイルの形式とつなぐ。画像のデコードはしない。
/// </summary>
public static class ImageFormats
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool IsPng(ReadOnlySpan<byte> data) => data.StartsWith(PngSignature);

    /// <summary>
    /// <paramref name="data"/> の先頭にある PNG を、その終わりまで返す。PNG として終わりまで読めないときは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// クリップボードのデータは、書いた大きさより後ろに余りが付いて読めることがある。
    /// 余りを残すと、同じ画像が違うデータになる。
    /// </remarks>
    public static byte[]? TrimPng(ReadOnlySpan<byte> data)
    {
        if (!IsPng(data))
        {
            return null;
        }

        // チャンクは、長さ 4 バイト、種類 4 バイト、中身、CRC 4 バイトの並び。
        long position = PngSignature.Length;
        while (position + 12 <= data.Length)
        {
            var chunk = data[(int)position..];
            var isEnd = chunk.Slice(4, 4).SequenceEqual("IEND"u8);

            position += 12L + BinaryPrimitives.ReadUInt32BigEndian(chunk);
            if (isEnd)
            {
                return position <= data.Length ? data[..(int)position].ToArray() : null;
            }
        }

        return null;
    }

    /// <summary>
    /// クリップボードの DIB（<c>CF_DIB</c>）を、BMP のファイルの内容にする。DIB として読めないときは <c>null</c>。
    /// </summary>
    public static byte[]? BmpFromDib(ReadOnlySpan<byte> dib)
    {
        const int FileHeaderSize = 14;
        const int InfoHeaderSize = 40;

        if (dib.Length < InfoHeaderSize)
        {
            return null;
        }

        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib);
        var bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
        var compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
        var usedColors = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
        if (headerSize < InfoHeaderSize)
        {
            return null;
        }

        // 色のマスクは、この大きさのヘッダーのときだけ後ろに続く。大きいヘッダーでは、中に入っている。
        var maskSize = headerSize > InfoHeaderSize ? 0 : compression switch
        {
            3 => 12, // BI_BITFIELDS
            6 => 16, // BI_ALPHABITFIELDS
            _ => 0,
        };
        var colors = usedColors > 0 ? usedColors : bitCount is > 0 and <= 8 ? 1u << bitCount : 0;

        var pixelOffset = headerSize + maskSize + colors * 4L;
        if (pixelOffset >= dib.Length)
        {
            return null;
        }

        var bmp = new byte[FileHeaderSize + dib.Length];
        "BM"u8.CopyTo(bmp);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(2), (uint)bmp.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(10), (uint)(FileHeaderSize + pixelOffset));
        dib.CopyTo(bmp.AsSpan(FileHeaderSize));

        return bmp;
    }

    /// <summary>
    /// 24 ビットの DIB（<c>CF_DIB</c>）を作る。
    /// </summary>
    /// <param name="premultipliedBgra">
    /// 1 ピクセルが 4 バイト（青・緑・赤・不透明度）で、上の行から隙間なく並ぶもの。
    /// 色には不透明度が掛けてある。透明なところは、白に重ねる。
    /// </param>
    public static byte[] DibOnWhite(ReadOnlySpan<byte> premultipliedBgra, int width, int height)
    {
        const int InfoHeaderSize = 40;

        // 行の長さは、4 バイトの倍数にそろえる。
        var rowSize = checked((width * 3 + 3) / 4 * 4);
        var dib = new byte[checked(InfoHeaderSize + rowSize * height)];

        BinaryPrimitives.WriteUInt32LittleEndian(dib, InfoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(20), (uint)(rowSize * height));

        for (var y = 0; y < height; y++)
        {
            // DIB は、下の行から並べる。
            var row = dib.AsSpan(InfoHeaderSize + (height - 1 - y) * rowSize, rowSize);
            var source = premultipliedBgra.Slice(y * width * 4, width * 4);

            for (var x = 0; x < width; x++)
            {
                var pixel = source.Slice(x * 4, 4);
                var white = 255 - pixel[3];

                row[x * 3] = (byte)(pixel[0] + white);
                row[x * 3 + 1] = (byte)(pixel[1] + white);
                row[x * 3 + 2] = (byte)(pixel[2] + white);
            }
        }

        return dib;
    }
}
