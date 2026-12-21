using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Sode;

/// <summary>
/// 通知領域のアイコンと、そのメニュー。
/// </summary>
/// <remarks>
/// 捨てないまま終了すると、ポインターを重ねるまで通知領域にアイコンが残る。
/// </remarks>
internal sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;
    private readonly WinForms.ToolStripMenuItem _showLauncherItem;

    /// <param name="showLauncher">アイコンのクリックか、メニューの「ランチャーを開く」で呼ばれる。</param>
    /// <param name="openSnippets">メニューの「スニペット…」で呼ばれる。</param>
    /// <param name="openSettings">メニューの「設定…」で呼ばれる。</param>
    /// <param name="quit">メニューの「sode を終了」で呼ばれる。</param>
    public TrayIcon(Action showLauncher, Action openSnippets, Action openSettings, Action quit)
    {
        _image = LoadImage();

        var menu = new WinForms.ContextMenuStrip();
        _showLauncherItem = new WinForms.ToolStripMenuItem("ランチャーを開く", null, (_, _) => showLauncher());
        menu.Items.Add(_showLauncherItem);
        menu.Items.Add("スニペット…", null, (_, _) => openSnippets());
        menu.Items.Add("設定…", null, (_, _) => openSettings());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("sode を終了", null, (_, _) => quit());

        _icon = new WinForms.NotifyIcon
        {
            Icon = _image,
            Text = "sode",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                showLauncher();
            }
        };
    }

    /// <summary>
    /// メニューの「ランチャーを開く」に添える、ホットキーの表示。
    /// </summary>
    public string HotKeyText
    {
        set => _showLauncherItem.ShortcutKeyDisplayString = value;
    }

    /// <summary>
    /// 通知領域から、<paramref name="text"/> の通知を出す。
    /// </summary>
    public void Notify(string text)
    {
        _icon.ShowBalloonTip(10_000, "sode", text, WinForms.ToolTipIcon.Warning);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }

    private static Drawing.Icon LoadImage()
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("Sode.sode.ico")!;

        // 通知領域は小さいアイコンの大きさで描く。ディスプレイの倍率に合う大きさを .ico から選ぶ。
        return new Drawing.Icon(stream, WinForms.SystemInformation.SmallIconSize);
    }
}
