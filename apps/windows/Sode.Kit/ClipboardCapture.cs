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
    /// <paramref name="clipboard"/> の今の内容から、履歴に入れるテキストを返す。入れないときは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// 次の内容は入れない。
    /// <list type="bullet">
    /// <item>テキストを含まない内容、空のテキスト、ファイルのコピー</item>
    /// <item>コピー元が「履歴に残さない」印を付けた内容</item>
    /// </list>
    /// </remarks>
    public static string? TextToRecord(IClipboard clipboard)
    {
        if (clipboard.Formats.Any(ExcludedFormats.Contains))
        {
            return null;
        }

        if (clipboard.ReadUInt32(CanIncludeInClipboardHistory) == 0)
        {
            return null;
        }

        return clipboard.Text is { Length: > 0 } text ? text : null;
    }

    // Windows が定める印。値が 0 のときに、クリップボードの履歴に入れないことを表す。
    // https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
    private const string CanIncludeInClipboardHistory = "CanIncludeInClipboardHistory";

    private static readonly HashSet<string> ExcludedFormats =
    [
        ExclusionFormat,

        // 上の印が定まる前から、パスワードマネージャー（KeePass など）が同じ意味で付けている印。
        "Clipboard Viewer Ignore",

        // ファイルのコピーに、名前やパスのテキストを添えるアプリがある。
        "FileDrop",
    ];
}
