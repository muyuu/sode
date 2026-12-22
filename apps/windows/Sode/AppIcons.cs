using System.Windows.Media;
using System.Windows.Threading;

namespace Sode;

/// <summary>
/// アプリやフォルダの、エクスプローラーに出るアイコン。一度読んだものは持っておく。UI のスレッドから使う。
/// </summary>
internal sealed class AppIcons
{
    private readonly Dictionary<string, Task<ImageSource?>> _icons = [];
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    /// <summary>
    /// <paramref name="path"/> のアイコンを <paramref name="show"/> に渡す。
    /// </summary>
    /// <remarks>
    /// 読み終えているときは戻る前に、そうでないときは読み終えてから、UI のスレッドで呼ぶ。
    /// アイコンを得られないもの（無いフォルダなど）では呼ばない。
    /// </remarks>
    /// <param name="path">ファイルかフォルダのパスか、<c>shell:AppsFolder\</c> で始まるアプリの名前。</param>
    public void Load(string path, Action<ImageSource> show)
    {
        if (!_icons.TryGetValue(path, out var loading))
        {
            // 読むのに時間のかかるアイコンがあるので、キー入力を止めないよう、UI のスレッドの外で読む。
            loading = Task.Run(() => StaThread.Run(() => ShellIcons.Load(path, IconSize)));
            _icons[path] = loading;
        }

        if (loading.IsCompletedSuccessfully)
        {
            if (loading.Result is { } icon)
            {
                show(icon);
            }

            return;
        }

        loading.ContinueWith(
            loaded =>
            {
                if (loaded.Result is { } icon)
                {
                    _dispatcher.InvokeAsync(() => show(icon));
                }
            },
            TaskContinuationOptions.OnlyOnRanToCompletion);
    }

    // 一覧には 24 の大きさで出す。倍率 200% のディスプレイでも粗くならない大きさで読む。
    private const int IconSize = 48;
}
