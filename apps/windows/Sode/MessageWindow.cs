using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Sode;

/// <summary>
/// 画面に出ないウインドウ。ホットキーと、クリップボードの変化を受ける。
/// </summary>
/// <remarks>
/// どちらも、知らせる先のウインドウが要る。ランチャーのウインドウとは別にして、
/// ランチャーが出ているかどうかに左右されないようにする。
/// </remarks>
internal sealed class MessageWindow : IDisposable
{
    private const int HotKeyId = 1;

    private readonly HwndSource _source;
    private bool _hotKeyRegistered;
    private bool _listeningToClipboard;

    /// <summary>登録したホットキーが押された。</summary>
    public event Action? HotKeyPressed;

    /// <summary>クリップボードの内容が変わった。このアプリが書いたときも知らせる。</summary>
    public event Action? ClipboardChanged;

    public MessageWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("sode")
        {
            ParentWindow = NativeMethods.HWND_MESSAGE,
            WindowStyle = 0,
        });
        _source.AddHook(HandleMessage);
    }

    /// <summary>
    /// <paramref name="modifiers"/> と <paramref name="virtualKey"/> の組み合わせを、ホットキーとして登録する。
    /// </summary>
    /// <exception cref="Win32Exception">登録できない。他のアプリが同じ組み合わせを登録しているときなど。</exception>
    public void RegisterHotKey(uint modifiers, uint virtualKey)
    {
        if (!NativeMethods.RegisterHotKey(
                _source.Handle, HotKeyId, modifiers | NativeMethods.MOD_NOREPEAT, virtualKey))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        _hotKeyRegistered = true;
    }

    /// <summary>
    /// クリップボードの変化を知らせ始める。
    /// </summary>
    /// <exception cref="Win32Exception">始められない。</exception>
    public void ListenToClipboard()
    {
        if (!NativeMethods.AddClipboardFormatListener(_source.Handle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        _listeningToClipboard = true;
    }

    public void Dispose()
    {
        if (_hotKeyRegistered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotKeyId);
        }

        if (_listeningToClipboard)
        {
            NativeMethods.RemoveClipboardFormatListener(_source.Handle);
        }

        _source.Dispose();
    }

    private IntPtr HandleMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case NativeMethods.WM_HOTKEY when wParam == HotKeyId:
                HotKeyPressed?.Invoke();
                handled = true;
                break;

            case NativeMethods.WM_CLIPBOARDUPDATE:
                ClipboardChanged?.Invoke();
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }
}
