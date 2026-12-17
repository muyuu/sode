namespace Sode.Kit;

/// <summary>
/// クリップボード。
/// </summary>
/// <remarks>
/// クリップボードは、他のアプリが開いている間は読み書きできない。
/// 読めないときは内容が無いものとして返し、例外は投げない。
/// </remarks>
public interface IClipboard
{
    /// <summary>
    /// 今の内容に付いている形式の名前。標準の形式は <c>System.Windows.DataFormats</c> の名前
    /// （<c>UnicodeText</c>、<c>FileDrop</c> など）、アプリが登録した形式は登録した名前。
    /// </summary>
    IReadOnlyCollection<string> Formats { get; }

    /// <summary>
    /// 今の内容のテキスト。テキストを含まないときは <c>null</c>。
    /// </summary>
    string? Text { get; }

    /// <summary>
    /// <paramref name="format"/> の形式のデータを、32 ビットの符号なし整数として読む。
    /// その形式が無いとき、4 バイトに満たないときは <c>null</c>。
    /// </summary>
    uint? ReadUInt32(string format);

    /// <summary>
    /// 内容を、テキストの <paramref name="text"/> だけに置き換える。置き換えられなかったら <c>false</c>。
    /// </summary>
    /// <param name="excludedFromHistory">
    /// <c>true</c> にすると、履歴に残さない印（<see cref="ClipboardCapture.ExclusionFormat"/>）を付ける。
    /// </param>
    bool TrySetText(string text, bool excludedFromHistory = false);
}
