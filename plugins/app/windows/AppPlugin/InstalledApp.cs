using Sode.Plugin;

namespace Sode.Plugins;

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
internal sealed record InstalledApp(string Id, string Name, string? Target = null)
{
    /// <summary>
    /// スタートメニューのアプリの <see cref="Id"/> の、AppUserModelID の前に付く部分。
    /// </summary>
    public const string StartMenuPrefix = @"shell:AppsFolder\";

    /// <summary>
    /// <see cref="Name"/> のほかに、入力と一致させる名前。言語の設定によらず、多くは英語。
    /// </summary>
    /// <remarks>
    /// <see cref="Name"/> と同じものと、重なるものは入らない。大文字と小文字は区別しない。
    /// 名前を読み取れないアプリでは空。
    /// </remarks>
    // 配列を持たせると、record の比較が参照の比較になり、同じアプリが等しくなくなる。
    public IReadOnlyList<string> OtherNames
    {
        get
        {
            var names = new List<string>();

            if (Id.StartsWith(StartMenuPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var appUserModelId = Id[StartMenuPrefix.Length..];
                names.AddRange(KnownAppNames.Of(appUserModelId));
                names.AddRange(AppIdentifierNames.FromAppUserModelId(appUserModelId));
            }

            if (Target is not null)
            {
                names.AddRange(AppIdentifierNames.FromPath(Target));
            }

            return
            [
                .. names
                    .Where(name => !name.Equals(Name, StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase),
            ];
        }
    }

    /// <summary>
    /// ランチャーに並べる候補。識別子は <see cref="Id"/>。
    /// </summary>
    public PluginItem ToItem() => new(Id, Name, OtherNames, null, new PluginIcon.File(Id));
}
