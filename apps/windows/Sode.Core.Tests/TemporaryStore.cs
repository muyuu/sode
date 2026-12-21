namespace Sode.Core.Tests;

/// <summary>
/// 捨てるときに消える、テスト用の保存先。
/// </summary>
/// <remarks>
/// 開いている履歴・スニペット・スニペットの管理・アプリを開いた記録は、保存先のファイルを掴んでいるので、これより先に捨てる。
/// </remarks>
internal sealed class TemporaryStore : IDisposable
{
    public string Directory { get; } =
        System.IO.Directory.CreateTempSubdirectory("sode-").FullName;

    /// <summary>
    /// 履歴の保存先。
    /// </summary>
    public string Path => System.IO.Path.Combine(Directory, "history.db");

    /// <summary>
    /// スニペットの保存先。
    /// </summary>
    public string SnippetsPath => System.IO.Path.Combine(Directory, "snippets.db");

    /// <summary>
    /// アプリを開いた記録の保存先。
    /// </summary>
    public string AppUsagePath => System.IO.Path.Combine(Directory, "usage.db");

    public void Dispose()
    {
        System.IO.Directory.Delete(Directory, recursive: true);
    }
}
