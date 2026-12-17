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
    /// 今の内容の画像を、PNG か BMP のファイルの内容にしたもの。画像を含まないときは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// コピー元が PNG を付けていれば、それを変えずに返す。
    /// 読むたびにデータの全体を受け取るので、画像が要るときにだけ読む。
    /// </remarks>
    byte[]? ImageData { get; }

    /// <summary>
    /// 今の内容のファイルのパス。コピーされたときの並び順。ファイルを含まないときは空。
    /// </summary>
    IReadOnlyList<string> FilePaths { get; }

    /// <summary>
    /// 今の内容に付いている、リンクのアドレス。無いときは <c>null</c>。
    /// </summary>
    string? LinkAddress { get; }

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

    /// <summary>
    /// 内容を、<paramref name="png"/> の画像だけに置き換える。置き換えられなかったら <c>false</c>。
    /// </summary>
    /// <remarks>
    /// 置き換えた内容の <see cref="ImageData"/> は、<paramref name="png"/> と同じになる。
    /// </remarks>
    bool TrySetImage(byte[] png);

    /// <summary>
    /// 内容を、<paramref name="paths"/> のファイルのコピーに置き換える。置き換えられなかったら <c>false</c>。
    /// ファイルがあるかは確かめない。
    /// </summary>
    bool TrySetFiles(IReadOnlyList<string> paths);
}
