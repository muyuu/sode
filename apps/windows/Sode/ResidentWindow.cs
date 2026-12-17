using System.ComponentModel;
using System.Windows;

namespace Sode;

/// <summary>
/// 設定などの、普通のウインドウ。閉じても、常駐は続く。
/// </summary>
/// <remarks>
/// 閉じても破棄されず、隠れるだけ。アプリが終わるまで、同じものを出し直す。
/// </remarks>
internal abstract class ResidentWindow : Window
{
    /// <summary>
    /// ウインドウを出して、前面にする。出ているときは、前面にするだけ。
    /// </summary>
    public void ShowInFront()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>
    /// 閉じようとしたときに呼ばれる。<c>false</c> を返すと、ウインドウは出たままになる。
    /// </summary>
    /// <remarks>
    /// アプリが終わるときも呼ばれる。そのときは、何を返しても閉じる。
    /// </remarks>
    protected virtual bool PrepareToClose() => true;

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        if (PrepareToClose())
        {
            Hide();
        }

        base.OnClosing(e);
    }
}
