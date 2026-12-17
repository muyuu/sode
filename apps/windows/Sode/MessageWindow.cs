using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Sode.Kit;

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
    private readonly HwndSource _source;
    private readonly HashSet<int> _hotKeyIds = [];

    private int _lastHotKeyId;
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
    /// <paramref name="hotKey"/> を、ホットキーとして登録する。返したものを捨てると、登録が外れる。
    /// 登録できなければ <c>null</c> を返す。他のアプリが同じ組み合わせを登録しているときなど。
    /// </summary>
    public IDisposable? RegisterHotKey(HotKey hotKey)
    {
        // 前のものを外す前に次のものを登録できるよう、登録ごとに別の識別子を使う。
        var id = _lastHotKeyId + 1;

        if (!NativeMethods.RegisterHotKey(
                _source.Handle, id, (uint)hotKey.Modifiers | NativeMethods.MOD_NOREPEAT, (uint)hotKey.VirtualKey))
        {
            Trace.TraceError($"ホットキーを登録できない: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
            return null;
        }

        _lastHotKeyId = id;
        _hotKeyIds.Add(id);

        return new HotKeyRegistration(this, id);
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
        foreach (var id in _hotKeyIds.ToList())
        {
            UnregisterHotKey(id);
        }

        if (_listeningToClipboard)
        {
            NativeMethods.RemoveClipboardFormatListener(_source.Handle);
        }

        _source.Dispose();
    }

    private void UnregisterHotKey(int id)
    {
        if (_hotKeyIds.Remove(id))
        {
            NativeMethods.UnregisterHotKey(_source.Handle, id);
        }
    }

    private IntPtr HandleMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            // 外した後にも、外す前に押されたものの知らせが届くことがある。
            case NativeMethods.WM_HOTKEY when _hotKeyIds.Contains((int)wParam):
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

    private sealed class HotKeyRegistration(MessageWindow window, int id) : IDisposable
    {
        public void Dispose() => window.UnregisterHotKey(id);
    }
}
