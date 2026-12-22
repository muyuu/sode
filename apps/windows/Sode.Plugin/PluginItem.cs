namespace Sode.Plugin;

/// <summary>
/// ランチャーに並べる候補。
/// </summary>
/// <param name="Id">
/// 渡し直しても同じものを指す値。1 つのプラグインの中で重ならない。よく使う候補を上に並べるために使う。
/// </param>
/// <param name="Name">一覧に見せる名前。</param>
/// <param name="OtherNames">
/// <paramref name="Name"/> のほかに、絞り込みで一致させる名前。英語の名前など。
/// </param>
/// <param name="Detail">行の右端に添える、種類などの短い文字。無いときは <c>null</c>。</param>
/// <param name="Icon">行の左端に出すアイコン。</param>
public sealed record PluginItem(
    string Id, string Name, IReadOnlyList<string> OtherNames, string? Detail, PluginIcon Icon);

/// <summary>
/// 候補のアイコン。
/// </summary>
public abstract record PluginIcon
{
    private PluginIcon()
    {
    }

    /// <summary>
    /// エクスプローラーが、ファイルやアプリに付けているアイコン。
    /// </summary>
    /// <param name="Path">フル パスか、<c>shell:AppsFolder\</c> で始まるアプリの名前。</param>
    public sealed record File(string Path) : PluginIcon;

    /// <summary>
    /// エクスプローラーが、<paramref name="Path"/> のフォルダに付けているアイコン。
    /// </summary>
    public sealed record Folder(string Path) : PluginIcon;

    /// <summary>
    /// Segoe MDL2 Assets の絵。
    /// </summary>
    /// <param name="Name">絵の 1 文字。</param>
    public sealed record Symbol(string Name) : PluginIcon;
}
