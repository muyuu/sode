namespace Sode.Plugins;

/// <summary>
/// フォルダを開けない理由のうち、開く前に分かるもの。
/// </summary>
internal enum FolderProblem
{
    /// <summary>その場所に何も無い。ドライブが外れているときも、これになる。</summary>
    NotFound,

    /// <summary>その場所にあるのは、フォルダでない。</summary>
    NotFolder,
}

/// <summary>
/// フォルダを開く前に、開けそうかを確かめる。
/// </summary>
internal static class FolderCheck
{
    /// <summary>
    /// <paramref name="path"/> のフォルダを開けない理由。開けそうなときは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// ネットワークのドライブでは、答えが返るまで時間がかかることがある。
    /// 読む権限が無いだけのフォルダは、無いものとして扱われる。
    /// </remarks>
    public static FolderProblem? Problem(string path)
    {
        if (Directory.Exists(path))
        {
            return null;
        }

        return File.Exists(path) ? FolderProblem.NotFolder : FolderProblem.NotFound;
    }
}
