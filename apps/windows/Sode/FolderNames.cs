using System.IO;
using System.Runtime.InteropServices;
using Sode.Core;

namespace Sode;

/// <summary>
/// フォルダの、エクスプローラーに出る名前。
/// </summary>
internal static class FolderNames
{
    private const uint SHGFI_DISPLAYNAME = 0x200;

    /// <summary>
    /// <paramref name="paths"/> のフォルダを、ランチャーに渡す形にする。
    /// </summary>
    public static LauncherFolder[] ToLauncherFolders(IEnumerable<string> paths) =>
        [.. paths.Select(path => new LauncherFolder(path, DisplayName(path)))];

    /// <summary>
    /// <paramref name="path"/> の、エクスプローラーに出る名前。ダウンロードなどは、言語の設定によって変わる。
    /// </summary>
    /// <remarks>
    /// フォルダが無いときは、パスの最後の名前。ドライブの直下では、パスそのもの。
    /// </remarks>
    public static string DisplayName(string path)
    {
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_DISPLAYNAME) != IntPtr.Zero
            && !string.IsNullOrEmpty(info.DisplayName))
        {
            return info.DisplayName;
        }

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return string.IsNullOrEmpty(name) ? path : name;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
}
