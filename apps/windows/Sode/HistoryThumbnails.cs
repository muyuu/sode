using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;
using Sode.Core;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 履歴の画像の項目を、一覧の行に収まる大きさに縮小したもの。
/// </summary>
internal static class HistoryThumbnails
{
    /// <summary>一覧での、縮小した画像の枠の大きさ。</summary>
    public const int FrameWidth = 72;

    /// <inheritdoc cref="FrameWidth"/>
    public const int FrameHeight = 36;

    // 倍率 200% のディスプレイでも粗くならない大きさで作る。
    private const int PixelsPerUnit = 2;

    /// <summary>
    /// <paramref name="history"/> の画像を、<paramref name="worker"/> で読む。呼び出した UI のスレッドから使う。
    /// </summary>
    public static ImageThumbnails<ImageSource> Create(History history, SerialWorker worker)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;

        return new ImageThumbnails<ImageSource>(
            capacity: 200,
            make: id => Make(history, id),
            runInBackground: (make, finish) => worker.Post(() =>
            {
                var thumbnail = make();
                dispatcher.InvokeAsync(() => finish(thumbnail));
            }));
    }

    private static ImageSource? Make(History history, ulong id)
    {
        try
        {
            return ImageConversion.Thumbnail(
                history.ImageData(id), FrameWidth * PixelsPerUnit, FrameHeight * PixelsPerUnit);
        }
        catch (HistoryException error)
        {
            Trace.TraceError($"画像を読めない: {error}");
            return null;
        }
    }
}
