namespace Sode.Plugins;

/// <summary>
/// 登録するフォルダのパスの、そろえ方と比べ方。
/// </summary>
internal static class FolderPath
{
    /// <summary>
    /// 大文字と小文字、末尾の区切りの有無、<c>..</c> などの書き方の違いを除いて、同じフォルダを指すか。
    /// </summary>
    public static bool IsSame(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// フル パスにし、末尾の区切りを落とす。ドライブの直下（<c>D:\</c>）は、そのまま。
    /// </summary>
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
