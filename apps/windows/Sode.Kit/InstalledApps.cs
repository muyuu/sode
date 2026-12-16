using System.Diagnostics;

namespace Sode.Kit;

/// <summary>
/// この PC に入っているアプリ。
/// </summary>
/// <remarks>
/// <see cref="Apps"/> は、最後に探したときのもの。入れたアプリや消したアプリは、次に探したときに反映される。
/// 作った直後は空。どのスレッドからでも呼べる。
/// </remarks>
public sealed class InstalledApps : IAppCatalog
{
    private readonly Func<IReadOnlyList<InstalledApp>> _scan;
    private readonly Lock _gate = new();

    private volatile IReadOnlyList<InstalledApp> _apps = [];
    private Task? _refreshing;

    /// <param name="scan">
    /// 今あるアプリを探して返す。呼び出したスレッドとは別のスレッドで呼ばれる。
    /// 順序と重複は問わない。
    /// </param>
    public InstalledApps(Func<IReadOnlyList<InstalledApp>> scan)
    {
        _scan = scan;
    }

    /// <summary>
    /// 名前の順。同じ識別子のものは 1 つにまとまり、名前の無いものは入らない。
    /// </summary>
    public IReadOnlyList<InstalledApp> Apps => _apps;

    public void Reload()
    {
        _ = RefreshAsync();
    }

    /// <summary>
    /// アプリを探し直して、<see cref="Apps"/> を置き換える。探し終えると完了する。
    /// </summary>
    /// <remarks>
    /// 探している間に呼ぶと、探し直さずに、それが終わるのを待つ。
    /// 探すのに失敗したときは、<see cref="Apps"/> は前のまま残る。
    /// </remarks>
    public Task RefreshAsync()
    {
        lock (_gate)
        {
            return _refreshing ??= Task.Run(Refresh);
        }
    }

    private void Refresh()
    {
        try
        {
            _apps = Arrange(_scan());
        }
        catch (Exception error)
        {
            Trace.TraceError($"アプリを探せない: {error}");
        }
        finally
        {
            lock (_gate)
            {
                _refreshing = null;
            }
        }
    }

    private static IReadOnlyList<InstalledApp> Arrange(IReadOnlyList<InstalledApp> found) =>
    [
        .. found
            .Where(app => !string.IsNullOrWhiteSpace(app.Name))
            .DistinctBy(app => app.Id)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase),
    ];
}
