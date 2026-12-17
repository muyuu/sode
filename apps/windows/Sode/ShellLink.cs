using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Sode;

/// <summary>
/// ショートカット（<c>.lnk</c>）のファイル。
/// </summary>
internal static class ShellLink
{
    /// <summary>
    /// <paramref name="shortcutPath"/> のショートカットが、引数なしで起動するファイルのフル パス。
    /// 引数を付けるもの、ファイルを指さないもの、読めないものは <c>null</c>。
    /// </summary>
    /// <remarks>
    /// 指す先を探し直さない。指す先が無くなっていても、書かれているパスを返す。
    /// シングルスレッド アパートメントのスレッドから呼ぶ。
    /// </remarks>
    public static string? TargetOf(string shortcutPath)
    {
        object? link = null;
        try
        {
            link = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkClass, throwOnError: true)!)!;
            ((IPersistFile)link).Load(shortcutPath, 0);
            var shellLink = (IShellLinkW)link;

            var arguments = new char[MaxArguments];
            if (shellLink.GetArguments(arguments, arguments.Length) == 0 && TextOf(arguments).Trim().Length > 0)
            {
                return null;
            }

            var path = new char[MaxPath];
            if (shellLink.GetPath(path, path.Length, IntPtr.Zero, 0) != 0)
            {
                return null;
            }

            var target = TextOf(path);
            return Path.IsPathFullyQualified(target) ? Path.GetFullPath(target) : null;
        }
        catch (Exception)
        {
            // 失敗は、HRESULT ごとに違う型の例外になる。指す先が分からなくても、ショートカットは起動できる。
            return null;
        }
        finally
        {
            if (link is not null)
            {
                Marshal.ReleaseComObject(link);
            }
        }
    }

    private static string TextOf(char[] buffer)
    {
        var end = Array.IndexOf(buffer, '\0');

        return new string(buffer, 0, end < 0 ? buffer.Length : end);
    }

    private const int MaxPath = 260;

    /// <summary>ショートカットに書ける引数の長さの上限（INFOTIPSIZE）。</summary>
    private const int MaxArguments = 1024;

    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-c000-000000000046");

    // メソッドの並びは、COM のインターフェイスの定義の順。呼ばないものは、並びの位置を保つためだけに置く。
    // 呼ぶものより後ろのメソッドは省いている。
    [ComImport]
    [Guid("000214f9-0000-0000-c000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath(
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] path,
            int capacity,
            IntPtr findData,
            uint flags);

        void GetIDList();

        void SetIDList();

        void GetDescription();

        void SetDescription();

        void GetWorkingDirectory();

        void SetWorkingDirectory();

        [PreserveSig]
        int GetArguments(
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] arguments,
            int capacity);
    }
}
