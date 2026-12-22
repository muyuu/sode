using System.Windows.Input;

namespace Sode;

/// <summary>
/// ランチャーの一覧の行を、上から数えた番号で確定するキー（Ctrl+1〜Ctrl+9）。
/// </summary>
internal static class LauncherRowKey
{
    /// <summary>
    /// 押されたキーが指す行の、0 から数えた位置。行を指すキーでなければ <c>null</c>。行があるかどうかは見ない。
    /// </summary>
    /// <param name="isRepeat">
    /// 押し続けて繰り返されたもの。<c>cb</c> の行を確定した後、履歴の行まで続けて確定してしまうため、行を指さない。
    /// </param>
    public static int? RowIndex(Key key, ModifierKeys modifiers, bool isRepeat)
    {
        if (modifiers != ModifierKeys.Control || isRepeat)
        {
            return null;
        }

        return key switch
        {
            >= Key.D1 and <= Key.D9 => key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad1,
            _ => null,
        };
    }

    /// <summary>
    /// 0 から数えて <paramref name="index"/> の位置の行に添える、その行を確定する数字。キーが無い行では <c>null</c>。
    /// </summary>
    public static string? Label(int index) => index is >= 0 and < 9 ? $"{index + 1}" : null;
}
