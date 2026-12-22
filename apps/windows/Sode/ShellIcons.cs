using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sode;

/// <summary>
/// エクスプローラーに出るアイコン。
/// </summary>
/// <remarks>
/// シングルスレッド アパートメントのスレッドから呼ぶ。
/// </remarks>
internal static class ShellIcons
{
    /// <summary>
    /// <paramref name="path"/> のアイコンを、どのスレッドからでも使える画像で返す。得られないときは <c>null</c>。
    /// </summary>
    /// <param name="path">ファイルかフォルダのパスか、<c>shell:AppsFolder\</c> で始まるアプリの名前。</param>
    /// <param name="size">1 辺のピクセル数。</param>
    public static ImageSource? Load(string path, int size)
    {
        IntPtr bitmap;
        try
        {
            SHCreateItemFromParsingName(
                path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
            try
            {
                if (factory.GetImage(new SIZE { Width = size, Height = size }, IconOnly, out bitmap) != 0)
                {
                    return null;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (Exception)
        {
            // 失敗は、HRESULT ごとに違う型の例外になる。アイコンが無くても、アプリは選べる。
            return null;
        }

        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();

            return source;
        }
        finally
        {
            NativeMethods.DeleteObject(bitmap);
        }
    }

    /// <summary>サムネイルではなく、アイコンだけを返す（SIIGBF_ICONONLY）。</summary>
    private const uint IconOnly = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Width;
        public int Height;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, uint flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        out IShellItemImageFactory item);
}
