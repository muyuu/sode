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
    /// 同じものが重なっていてよい。重なったときは、先に返したものが残る。
    /// </param>
    public InstalledApps(Func<IReadOnlyList<InstalledApp>> scan)
    {
        _scan = scan;
    }

    /// <summary>
    /// 名前の順。名前の無いものは入らない。
    /// </summary>
    /// <remarks>
    /// <see cref="InstalledApp.Id"/> が同じものと、<see cref="InstalledApp.Target"/> が同じものは、
    /// 先に見つかった 1 つにまとまる。
    /// </remarks>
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

    private static IReadOnlyList<InstalledApp> Arrange(IReadOnlyList<InstalledApp> found)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var apps = new List<InstalledApp>();
        foreach (var app in found)
        {
            if (string.IsNullOrWhiteSpace(app.Name) || !ids.Add(app.Id))
            {
                continue;
            }

            if (app.Target is { } target && !targets.Add(target))
            {
                continue;
            }

            apps.Add(app);
        }

        return [.. apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
