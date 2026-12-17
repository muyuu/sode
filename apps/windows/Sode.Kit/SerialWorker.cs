using System.Collections.Concurrent;

namespace Sode.Kit;

/// <summary>
/// 渡された処理を、1 本の専用のスレッドで、渡された順に 1 つずつ行う。
/// </summary>
public sealed class SerialWorker : IDisposable
{
    private readonly BlockingCollection<Action> _works = new();
    private readonly Thread _thread;

    /// <param name="name">スレッドの名前。デバッガーで見分けるためのもの。</param>
    public SerialWorker(string name)
    {
        _thread = new Thread(() =>
        {
            foreach (var work in _works.GetConsumingEnumerable())
            {
                work();
            }
        })
        {
            Name = name,
            IsBackground = true,
        };
        _thread.Start();
    }

    /// <summary>
    /// <paramref name="work"/> を、先に渡されたものが終わってから行う。待たずに戻る。
    /// </summary>
    /// <param name="work">例外を投げないもの。投げると、アプリが終了する。</param>
    public void Post(Action work) => _works.Add(work);

    /// <summary>
    /// 渡されたものがすべて終わるまで待って、スレッドを終える。この後は、処理を渡せない。
    /// </summary>
    public void Dispose()
    {
        _works.CompleteAdding();
        _thread.Join();
        _works.Dispose();
    }
}
