using System.ComponentModel;
using System.Runtime.InteropServices;
using Sode.Kit;

namespace Sode;

/// <summary>
/// OS の操作を、OS に頼んで行う。
/// </summary>
internal static class SystemControl
{
    /// <summary>
    /// <paramref name="command"/> を行う。頼めたら戻る。
    /// </summary>
    /// <exception cref="Win32Exception">OS が頼みを受けられなかった。</exception>
    public static void Perform(SystemCommand command)
    {
        switch (command)
        {
            case SystemCommand.Sleep:
                Sleep();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    private static void Sleep()
    {
        // 休止状態ではなくスリープにする。起こすきっかけ（タイマーなど）も、普段どおり効かせる。
        if (!SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool forceCritical,
        [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);
}
