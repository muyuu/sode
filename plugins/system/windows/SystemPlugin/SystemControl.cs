using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Sode.Plugins;

/// <summary>
/// OS の操作を、OS に頼んで行う。
/// </summary>
internal static class SystemControl
{
    private const uint EWX_LOGOFF = 0x0;
    private const uint EWX_SHUTDOWN = 0x1;
    private const uint EWX_REBOOT = 0x2;
    private const uint EWX_POWEROFF = 0x8;
    private const uint EWX_HYBRID_SHUTDOWN = 0x400000;

    private const uint SHTDN_REASON_FLAG_PLANNED = 0x80000000;

    private const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
    private const uint TOKEN_QUERY = 0x8;
    private const uint SE_PRIVILEGE_ENABLED = 0x2;
    private const int ERROR_NOT_ALL_ASSIGNED = 1300;

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const ushort VK_VOLUME_MUTE = 0xAD;

    /// <summary>
    /// <paramref name="command"/> を行う。頼めたら戻る。
    /// </summary>
    /// <remarks>
    /// 再起動・シャットダウン・サインアウトは、スタート メニューからと同じ手順で行う。
    /// 保存していない書類があれば、そのアプリが保存を尋ね、止めることもできる。戻った時点では、まだ終わっていない。
    /// </remarks>
    /// <exception cref="Win32Exception">OS が頼みを受けられなかった。</exception>
    public static void Perform(SystemCommand command)
    {
        switch (command)
        {
            case SystemCommand.Sleep:
                Sleep();
                break;

            case SystemCommand.LockScreen:
                Check(LockWorkStation());
                break;

            case SystemCommand.LogOut:
                Check(ExitWindowsEx(EWX_LOGOFF, SHTDN_REASON_FLAG_PLANNED));
                break;

            case SystemCommand.Restart:
                EnableShutdownPrivilege();
                Check(ExitWindowsEx(EWX_REBOOT, SHTDN_REASON_FLAG_PLANNED));
                break;

            case SystemCommand.ShutDown:
                EnableShutdownPrivilege();
                // 高速スタートアップが有効なら、スタート メニューと同じく、次の起動を速くする形で終わる。
                Check(ExitWindowsEx(
                    EWX_SHUTDOWN | EWX_POWEROFF | EWX_HYBRID_SHUTDOWN, SHTDN_REASON_FLAG_PLANNED));
                break;

            case SystemCommand.ToggleMute:
                ToggleMute();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    private static void Sleep()
    {
        // 休止状態ではなくスリープにする。起こすきっかけ（タイマーなど）も、普段どおり効かせる。
        Check(SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false));
    }

    // 再起動とシャットダウンは、この権限を有効にしてから頼む。権限そのものは、普通のユーザーも持っている。
    private static void EnableShutdownPrivilege()
    {
        Check(OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token));
        try
        {
            Check(LookupPrivilegeValue(null, "SeShutdownPrivilege", out var luid));

            var privileges = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED,
            };
            Check(AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero));

            // 持っていない権限は、成功を返したうえで、この値で知らせる。
            if (Marshal.GetLastWin32Error() == ERROR_NOT_ALL_ASSIGNED)
            {
                throw new Win32Exception(ERROR_NOT_ALL_ASSIGNED);
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    // キーボードのミュートのキーと同じ。今の出力デバイスで切り替わり、Windows が音量の表示を出す。
    private static void ToggleMute()
    {
        INPUT Key(uint flags) => new()
        {
            Type = INPUT_KEYBOARD,
            Data = new InputUnion
            {
                Keyboard = new KEYBDINPUT { VirtualKey = VK_VOLUME_MUTE, Flags = flags },
            },
        };

        INPUT[] inputs = [Key(0), Key(KEYEVENTF_KEYUP)];
        var sent = SendInput(
            (uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        Check(sent == inputs.Length);
    }

    private static void Check(bool succeeded)
    {
        if (!succeeded)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    // 権限を 1 つだけ持つ形。Windows の定義は可変長の並び。
    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public InputUnion Data;
    }

    // SendInput は INPUT の大きさを確かめる。大きさは共用体の最も大きい型（MOUSEINPUT）で決まるので、
    // 使わない型も並べる。
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT Mouse;

        [FieldOffset(0)]
        public KEYBDINPUT Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] INPUT[] inputs, int size);

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool forceCritical,
        [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ExitWindowsEx(uint flags, uint reason);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out LUID luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TOKEN_PRIVILEGES newState,
        uint bufferLength, IntPtr previousState, IntPtr returnLength);
}
