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
        _image = DrawImage();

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

    private static Drawing.Icon DrawImage()
    {
        using var bitmap = new Drawing.Bitmap(32, 32);
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        using (var background = new Drawing.SolidBrush(Drawing.Color.FromArgb(0x2D, 0x6C, 0xDF)))
        using (var font = new Drawing.Font("Segoe UI", 20, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel))
        using (var format = new Drawing.StringFormat
        {
            Alignment = Drawing.StringAlignment.Center,
            LineAlignment = Drawing.StringAlignment.Center,
        })
        {
            graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Drawing.Color.Transparent);
            graphics.FillEllipse(background, 1, 1, 30, 30);
            graphics.DrawString("s", font, Drawing.Brushes.White, new Drawing.RectangleF(0, 0, 32, 30), format);
        }

        // GetHicon が作るアイコンは、複製してから自分で破棄する。FromHandle のアイコンは、破棄してもハンドルを解放しない。
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)borrowed.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
