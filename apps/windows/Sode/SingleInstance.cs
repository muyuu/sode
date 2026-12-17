namespace Sode;

/// <summary>
/// 同じユーザーのセッションで、このアプリを 1 つだけ動かすための印。
/// </summary>
/// <remarks>
/// 先に起動していたものが持ち続け、終了するときに捨てる。
/// </remarks>
internal sealed class SingleInstance : IDisposable
{
    // Local\ は、ログオンしているセッションごとに別の名前空間。
    private const string MutexName = @"Local\io.github.muyuu.sode";
    private const string ShowEventName = @"Local\io.github.muyuu.sode.show";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showRequested;
    private RegisteredWaitHandle? _waiting;

    private SingleInstance(Mutex mutex, EventWaitHandle showRequested)
    {
        _mutex = mutex;
        _showRequested = showRequested;
    }

    /// <summary>
    /// まだ起動していなければ、印を持って返す。起動済みなら <c>null</c> を返す。
    /// </summary>
    /// <param name="asksToShow">起動済みのときに、そちらにランチャーを出すよう頼むか。</param>
    public static SingleInstance? Acquire(bool asksToShow)
    {
        var showRequested = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var mutex = new Mutex(initiallyOwned: false, MutexName, out var createdNew);

        if (!createdNew)
        {
            if (asksToShow)
            {
                showRequested.Set();
            }

            mutex.Dispose();
            showRequested.Dispose();
            return null;
        }

        return new SingleInstance(mutex, showRequested);
    }

    /// <summary>
    /// 後から起動されたものにランチャーを出すよう頼まれるたびに、<paramref name="show"/> を呼ぶ。
    /// 呼ぶのは、スレッド プールのスレッド。
    /// </summary>
    public void OnShowRequested(Action show)
    {
        _waiting = ThreadPool.RegisterWaitForSingleObject(
            _showRequested, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _waiting?.Unregister(null);
        _showRequested.Dispose();
        _mutex.Dispose();
    }
}
