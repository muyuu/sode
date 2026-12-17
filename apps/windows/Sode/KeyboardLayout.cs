using Sode.Kit;

namespace Sode;

/// <summary>
/// 今のキーボードの配列。
/// </summary>
internal static class KeyboardLayout
{
    /// <summary>
    /// 「Alt+Space」のような、<paramref name="hotKey"/> の表示。
    /// </summary>
    public static string Describe(HotKey hotKey) => hotKey.ToDisplayString(TypedCharacter);

    private static char? TypedCharacter(int virtualKey)
    {
        // 下位 16 ビットが文字。最上位のビットは、次の文字と合わさるキー（アクセント記号など）の印。
        var character = (char)(NativeMethods.MapVirtualKey((uint)virtualKey, NativeMethods.MAPVK_VK_TO_CHAR) & 0xFFFF);

        return character == '\0' ? null : character;
    }
}
