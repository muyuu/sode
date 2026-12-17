using System.Diagnostics;
using Sode.Core;

namespace Sode.Kit;

/// <summary>
/// コピーされた内容を、履歴に入れる。
/// </summary>
/// <remarks>
/// 画像の変換と保存先への書き込みは、呼び出したスレッドの外で行う。
/// </remarks>
public sealed class HistoryRecorder : IDisposable
{
    private readonly History _history;
    private readonly Func<byte[], byte[]?> _toPng;

    // 画像だけを別に変換すると、後からコピーしたものが先に入り、履歴の並びが入れ替わる。
    private readonly SerialWorker _worker = new("sode recorder");

    /// <param name="toPng">
    /// 画像のファイルの内容を PNG にする。画像として読めないときは <c>null</c> を返す。
    /// 呼び出したスレッドの外で呼ばれる。
    /// </param>
    public HistoryRecorder(History history, Func<byte[], byte[]?> toPng)
    {
        _history = history;
        _toPng = toPng;
    }

    /// <summary>
    /// <paramref name="content"/> を履歴の先頭に入れる。
    /// </summary>
    /// <remarks>
    /// 入るのは、戻った後になる。続けて呼ぶと、呼んだ順に入る。
    /// 大きすぎる画像や、画像として読めないものは入らない。入らなくても、次の内容には影響しない。
    /// </remarks>
    /// <param name="copiedAt">コピーされた時刻（UTC）。</param>
    public void Record(CopiedContent content, DateTime copiedAt) => _worker.Post(() =>
    {
        try
        {
            Add(content, copiedAt);
        }
        catch (HistoryException error)
        {
            Trace.TraceError($"履歴に追加できない: {error}");
        }
    });

    /// <summary>
    /// それまでに渡された内容が、すべて履歴に入るまで待つ。この後は使えない。
    /// </summary>
    public void Dispose() => _worker.Dispose();

    private void Add(CopiedContent content, DateTime copiedAt)
    {
        switch (content)
        {
            case CopiedContent.Text text:
                _history.Add(text.Value, copiedAt);
                break;

            case CopiedContent.Image image when _toPng(image.Data) is { } png:
                _history.AddImage(png, copiedAt);
                break;

            case CopiedContent.Image:
                Trace.TraceError("コピーされた画像を読めないため、履歴に追加できない");
                break;

            case CopiedContent.Files files:
                _history.AddFiles([.. files.Paths], copiedAt);
                break;
        }
    }
}
