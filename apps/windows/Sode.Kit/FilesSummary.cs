namespace Sode.Kit;

/// <summary>
/// 履歴の項目のファイルを、一覧の 1 行に収めて見せるための要約。
/// </summary>
/// <param name="Line">
/// フォルダを除いた名前を、並び順に「、」でつなげたもの。先頭の 300 文字まで。
/// 名前の無いパス（ドライブのルート）は、パスのまま並べる。
/// </param>
/// <param name="Count">ファイルの数。</param>
public readonly record struct FilesSummary(string Line, int Count)
{
    public static FilesSummary Of(IReadOnlyList<string> paths)
    {
        // 名前は 1 文字以上あるので、これより後ろの名前は見えない。
        var names = paths.Take(EntrySummary.LengthLimit).Select(NameOf);

        return new FilesSummary(EntrySummary.Of(string.Join('、', names)).Line, paths.Count);
    }

    private static string NameOf(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));

        return name.Length > 0 ? name : path;
    }
}
