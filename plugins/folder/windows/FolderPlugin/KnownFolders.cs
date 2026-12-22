using System.Runtime.InteropServices;

namespace Sode.Plugins;

/// <summary>
/// Windows が場所を決めている、ユーザーのフォルダ。
/// </summary>
internal static class KnownFolders
{
    // FOLDERID_Downloads。.NET の Environment.SpecialFolder には無い。
    private static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>
    /// ダウンロード・デスクトップ・ドキュメントのフル パス。場所を得られないものは含まない。
    /// </summary>
    /// <remarks>
    /// 使う人が場所を移していれば、移した先になる。
    /// </remarks>
    public static IReadOnlyList<string> Everyday()
    {
        string?[] paths =
        [
            PathOf(Downloads),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        ];

        return [.. paths.Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)];
    }

    private static string? PathOf(Guid folder)
    {
        if (SHGetKnownFolderPath(folder, 0, IntPtr.Zero, out var path) != 0)
        {
            Marshal.FreeCoTaskMem(path);
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(path);
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, IntPtr token, out IntPtr path);
}
