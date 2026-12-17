namespace Sode.Kit;

/// <summary>
/// クリップボードの内容のうち、履歴に入れるものを決める。
/// </summary>
public static class ClipboardCapture
{
    /// <summary>
    /// 内容を履歴に残さないことを表す、クリップボードの形式。Windows が定める印で、値は問わず、付いていることに意味がある。
    /// </summary>
    /// <remarks>
    /// 付けた内容は、Windows のクリップボードの履歴にも、ほかのデバイスとの同期にも入らない。
    /// https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
    /// </remarks>
    public const string ExclusionFormat = "ExcludeClipboardContentFromMonitorProcessing";

    /// <summary>
    /// <paramref name="clipboard"/> の今の内容から、履歴に入れるものを返す。入れないときは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// 複数の種類の内容があるときは、次の順で最初に当てはまるものだけを返す。
    /// <list type="number">
    /// <item>ファイル。画像ファイルのコピーも、画像ではなくファイルになる。</item>
    /// <item>テキスト。ただし、画像に添えられた、リンクのアドレスだけのテキストは除く。</item>
    /// <item>画像</item>
    /// </list>
    /// どれも含まない内容と、コピー元が「履歴に残さない」印を付けた内容は入れない。
    /// </remarks>
    public static CopiedContent? ContentToRecord(IClipboard clipboard)
    {
        var formats = clipboard.Formats;
        if (formats.Any(ExcludedFormats.Contains) || clipboard.ReadUInt32(CanIncludeInClipboardHistory) == 0)
        {
            return null;
        }

        // ファイルのコピーに、名前やパスのテキストを添えるアプリがある。
        // パスを読めなくても、それをコピーされたものとして扱わない。
        if (formats.Contains(FileFormat))
        {
            return clipboard.FilePaths is { Count: > 0 } paths ? new CopiedContent.Files(paths) : null;
        }

        var text = clipboard.Text is { Length: > 0 } value ? new CopiedContent.Text(value) : null;
        if (text is not null && !IsLinkAddress(text.Value, clipboard))
        {
            return text;
        }

        return clipboard.ImageData is { } image ? new CopiedContent.Image(image) : text;
    }

    /// <summary>
    /// <paramref name="text"/> が、コピーされたもののアドレスを書いただけのものか。
    /// </summary>
    /// <remarks>
    /// 画像のコピーに、画像のアドレスをリンクとテキストの両方で添えるブラウザがある。
    /// </remarks>
    private static bool IsLinkAddress(string text, IClipboard clipboard) =>
        clipboard.LinkAddress is { } link && ReadableAddress(text) == ReadableAddress(link);

    // 同じアドレスでも、エンコードされた文字を、片方だけ読める形に直してあることがある。
    private static string ReadableAddress(string address)
    {
        var encoded = Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) ? uri.AbsoluteUri : address;

        return Uri.UnescapeDataString(encoded);
    }

    private const string FileFormat = "FileDrop";

    // Windows が定める印。値が 0 のときに、クリップボードの履歴に入れないことを表す。
    // https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
    private const string CanIncludeInClipboardHistory = "CanIncludeInClipboardHistory";

    private static readonly HashSet<string> ExcludedFormats =
    [
        ExclusionFormat,

        // 上の印が定まる前から、パスワードマネージャー（KeePass など）が同じ意味で付けている印。
        "Clipboard Viewer Ignore",
    ];
}
