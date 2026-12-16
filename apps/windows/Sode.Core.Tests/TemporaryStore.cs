namespace Sode.Core.Tests;

/// <summary>
/// 捨てるときに消える、テスト用の保存先。
/// </summary>
/// <remarks>
/// 開いている履歴は保存先のファイルを掴んでいるので、これより先に捨てる。
/// </remarks>
internal sealed class TemporaryStore : IDisposable
{
    public string Directory { get; } =
        System.IO.Directory.CreateTempSubdirectory("sode-").FullName;

    public string Path => System.IO.Path.Combine(Directory, "history.db");

    public void Dispose()
    {
        System.IO.Directory.Delete(Directory, recursive: true);
    }
}
