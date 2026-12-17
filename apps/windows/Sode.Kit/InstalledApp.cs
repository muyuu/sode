namespace Sode.Kit;

/// <summary>
/// ランチャーから起動できるアプリ。
/// </summary>
/// <param name="Id">
/// アプリを開くときに OS に渡す名前。スタートメニューのアプリは <c>shell:AppsFolder\</c> で始まる名前、
/// フォルダから見つけたものはファイルのパス。同じものは同じ値になる。大文字と小文字は区別しない。
/// </param>
/// <param name="Name">一覧に見せる名前。</param>
/// <param name="Target">
/// 引数なしで起動する実行ファイルのフル パス。引数を付けて起動するものと、分からないものは <c>null</c>。
/// これが同じアプリは、同じものとして 1 つにまとめられる。大文字と小文字は区別しない。
/// </param>
public sealed record InstalledApp(string Id, string Name, string? Target = null);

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
