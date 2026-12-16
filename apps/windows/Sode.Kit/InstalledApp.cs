namespace Sode.Kit;

/// <summary>
/// ランチャーから起動できるアプリ。
/// </summary>
/// <param name="Id">アプリを開くときに OS に渡す識別子。同じアプリは同じ値になる。</param>
/// <param name="Name">一覧に見せる名前。スタートメニューに出る名前と同じで、言語の設定によって変わる。</param>
public sealed record InstalledApp(string Id, string Name);

/// <summary>
/// ランチャーに並べるアプリの出どころ。
/// </summary>
public interface IAppCatalog
{
    /// <summary>
    /// 今あるアプリ。並びは、同じ強さで一致したときに一覧に出す順。
    /// </summary>
    /// <remarks>
    /// キー入力のたびに読まれるので、読むたびに探し直さない。
    /// </remarks>
    IReadOnlyList<InstalledApp> Apps { get; }

    /// <summary>
    /// アプリの探し直しを始める。終わるのを待たずに戻り、終わると <see cref="Apps"/> が置き換わる。
    /// </summary>
    void Reload();
}
