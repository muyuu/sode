using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sode;

/// <summary>
/// 貼り付けのキー操作（Ctrl+V）。
/// </summary>
internal static class PasteKeystroke
{
    /// <summary>
    /// 前面のウインドウに Ctrl+V を送る。
    /// </summary>
    /// <remarks>
    /// 管理者として動いているアプリのウインドウには、届かない（Windows が、権限の低いプロセスからの
    /// 入力を通さない）。そのときも、クリップボードには内容が入っている。
    /// </remarks>
    public static void Send()
    {
        var inputs = Inputs();

        var sent = NativeMethods.SendInput(
            (uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
        if (sent != inputs.Length)
        {
            Trace.TraceError($"貼り付けのキー操作を送れない: {Marshal.GetLastWin32Error()}");
        }
    }

    /// <summary>
    /// Ctrl を押す、V を押す、V を離す、Ctrl を離す、の順。
    /// </summary>
    internal static NativeMethods.INPUT[] Inputs() =>
    [
        Key(NativeMethods.VK_CONTROL, up: false),
        Key(NativeMethods.VK_V, up: false),
        Key(NativeMethods.VK_V, up: true),
        Key(NativeMethods.VK_CONTROL, up: true),
    ];

    private static NativeMethods.INPUT Key(ushort virtualKey, bool up) => new()
    {
        Type = NativeMethods.INPUT_KEYBOARD,
        Data = new NativeMethods.InputUnion
        {
            Keyboard = new NativeMethods.KEYBDINPUT
            {
                VirtualKey = virtualKey,
                Flags = up ? NativeMethods.KEYEVENTF_KEYUP : 0,
            },
        },
    };
}
