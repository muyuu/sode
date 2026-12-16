using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sode.Kit;

namespace Sode;

/// <summary>
/// スタートメニューに出るアプリ。シェルの「アプリケーション」フォルダ（<c>shell:AppsFolder</c>）から得る。
/// </summary>
/// <remarks>
/// このフォルダには、スタートメニューのショートカットと、ストアから入れたアプリの両方が並ぶ。
/// アプリの識別子は、このフォルダの中での名前（AppUserModelID）。
/// シングルスレッド アパートメントのスレッドから呼ぶ。
/// </remarks>
internal static class ShellApps
{
    /// <summary>
    /// 今あるアプリを返す。順序は決まっていない。
    /// </summary>
    public static IReadOnlyList<InstalledApp> Scan()
    {
        SHGetKnownFolderItem(AppsFolder, 0, IntPtr.Zero, typeof(IShellItem).GUID, out var folder);
        folder.BindToHandler(IntPtr.Zero, EnumItemsHandler, typeof(IEnumShellItems).GUID, out var handler);
        var items = (IEnumShellItems)handler;

        var apps = new List<InstalledApp>();
        while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
        {
            try
            {
                item.GetDisplayName(SIGDN.ParentRelativeParsing, out var id);
                item.GetDisplayName(SIGDN.NormalDisplay, out var name);

                apps.Add(new InstalledApp(id, name));
            }
            catch (COMException error)
            {
                Trace.TraceWarning($"名前を読めないアプリを飛ばす: {error.Message}");
            }
            finally
            {
                Marshal.ReleaseComObject(item);
            }
        }

        return apps;
    }

    /// <summary>
    /// <paramref name="app"/> を開く。
    /// </summary>
    /// <exception cref="Win32Exception">開けない。</exception>
    public static void Open(InstalledApp app)
    {
        using var process = Process.Start(new ProcessStartInfo(ParsingName(app))
        {
            UseShellExecute = true,
        });
    }

    /// <summary>
    /// <paramref name="app"/> のアイコンを、どのスレッドからでも使える画像で返す。得られないときは <c>null</c>。
    /// </summary>
    /// <param name="size">1 辺のピクセル数。</param>
    public static ImageSource? LoadIcon(InstalledApp app, int size)
    {
        IntPtr bitmap;
        try
        {
            SHCreateItemFromParsingName(
                ParsingName(app), IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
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

    private static string ParsingName(InstalledApp app) => $@"shell:AppsFolder\{app.Id}";

    private static readonly Guid AppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");

    /// <summary>フォルダの中身を列挙するハンドラー（BHID_EnumItems）。</summary>
    private static readonly Guid EnumItemsHandler = new("94f60519-2850-4924-aa5a-d15e84868039");

    /// <summary>サムネイルではなく、アイコンだけを返す（SIIGBF_ICONONLY）。</summary>
    private const uint IconOnly = 0x4;

    private enum SIGDN : uint
    {
        NormalDisplay = 0x00000000,
        ParentRelativeParsing = 0x80018001,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Width;
        public int Height;
    }

    // メソッドの並びは、COM のインターフェイスの定義の順。使わないものも省けない。
    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(
            IntPtr bindContext,
            [MarshalAs(UnmanagedType.LPStruct)] Guid handler,
            [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out object result);

        void GetParent(out IShellItem parent);

        void GetDisplayName(SIGDN form, [MarshalAs(UnmanagedType.LPWStr)] out string name);

        void GetAttributes(uint mask, out uint attributes);

        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [Guid("70629033-e363-4a28-a567-0db78006e6d7")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint count, out IShellItem item, out uint fetched);

        void Skip(uint count);

        void Reset();

        void Clone(out IEnumShellItems copy);
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, uint flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetKnownFolderItem(
        [MarshalAs(UnmanagedType.LPStruct)] Guid folder,
        uint flags,
        IntPtr token,
        [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        out IShellItem item);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        out IShellItemImageFactory item);
}
