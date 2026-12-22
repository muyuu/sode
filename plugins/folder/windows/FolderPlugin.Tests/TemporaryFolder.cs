namespace Sode.Plugins.Tests;

/// <summary>
/// 捨てるときに中身ごと消える、テスト用のフォルダ。
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string FullPath { get; } = Directory.CreateTempSubdirectory("sode-").FullName;

    public void Dispose()
    {
        Directory.Delete(FullPath, recursive: true);
    }
}
