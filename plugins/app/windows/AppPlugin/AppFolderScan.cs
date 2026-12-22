namespace Sode.Plugins;

/// <summary>
/// 登録したフォルダから、アプリとして並べるファイルを探す。
/// </summary>
/// <remarks>
/// ディスクを読むので、遅いドライブでは時間がかかる。UI のスレッドからは呼ばない。
/// </remarks>
internal static class AppFolderScan
{
    /// <summary>
    /// 下の階層も探すフォルダで、登録したフォルダから何階層下まで探すか。
    /// </summary>
    public const int MaxDepth = 3;

    /// <summary>
    /// <paramref name="folders"/> の中の実行ファイル（<c>.exe</c>）とショートカット（<c>.lnk</c>）を、
    /// アプリとして返す。名前は、ファイル名から拡張子を除いたもの。
    /// </summary>
    /// <remarks>
    /// 無いフォルダと読めないフォルダは、下の階層のものも含めて、飛ばす。
    /// リンクのフォルダ（ジャンクション、シンボリック リンク）の中は探さない。
    /// 返す順は、フォルダの順、その中ではパスの順。
    /// </remarks>
    /// <param name="shortcutTarget">
    /// ショートカットのパスを受け取り、それが引数なしで起動する実行ファイルのフル パスを返す。
    /// 引数を付けるものと、分からないものは <c>null</c>。
    /// </param>
    public static IReadOnlyList<InstalledApp> Apps(
        IEnumerable<AppFolder> folders, Func<string, string?> shortcutTarget)
    {
        var apps = new List<InstalledApp>();

        foreach (var folder in folders)
        {
            var files = new List<string>();
            Collect(new DirectoryInfo(folder.Path), folder.IncludesSubfolders ? MaxDepth : 0, files);
            files.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var target = IsExecutable(file) ? file : shortcutTarget(file);

                apps.Add(new InstalledApp(file, Path.GetFileNameWithoutExtension(file), target));
            }
        }

        return apps;
    }

    /// <summary>
    /// <paramref name="path"/> のフォルダがあって、中を読めるか。
    /// </summary>
    public static bool CanRead(string path)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            entries.MoveNext();

            return true;
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            return false;
        }
    }

    private static void Collect(DirectoryInfo directory, int depthLeft, List<string> files)
    {
        FileSystemInfo[] entries;
        try
        {
            entries = directory.GetFileSystemInfos();
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            return;
        }

        foreach (var entry in entries)
        {
            if (entry is DirectoryInfo subfolder)
            {
                // リンクをたどると、上の階層へ戻って同じところを回り続けることがある。
                if (depthLeft > 0 && !subfolder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    Collect(subfolder, depthLeft - 1, files);
                }
            }
            else if (IsExecutable(entry.Name) || IsShortcut(entry.Name))
            {
                files.Add(entry.FullName);
            }
        }
    }

    private static bool IsExecutable(string path) =>
        Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);

    private static bool IsShortcut(string path) =>
        Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase);

    private static bool IsUnreadable(Exception error) =>
        error is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or NotSupportedException;
}
