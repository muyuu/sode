using System.Buffers.Binary;

namespace Sode.Kit.Tests;

internal static class TestImages
{
    /// <summary>
    /// チャンクの並びだけが正しい PNG。画像としてはデコードできない。
    /// </summary>
    public static byte[] Png(uint width, uint height, int bodyLength = 0)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), height);

        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. Chunk("IHDR"u8, header),
            .. Chunk("IDAT"u8, new byte[bodyLength]),
            .. Chunk("IEND"u8, []),
        ];
    }

    private static byte[] Chunk(ReadOnlySpan<byte> type, byte[] body)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, body.Length);

        return [.. length, .. type, .. body, 0, 0, 0, 0];
    }
}
