using System.IO;

namespace Sode.Tests;

public class ShellIconsTests
{
    [Fact]
    public void ファイルのアイコンを_ほかのスレッドで使える画像として読める()
    {
        var notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");

        var icon = StaThread.Run(() => ShellIcons.Load(notepad, 48));

        Assert.NotNull(icon);
        Assert.True(icon.IsFrozen);
        Assert.True(icon.Width > 0);
    }

    [Fact]
    public void スタートメニューのアプリのアイコンを_シェルに渡す名前で読める()
    {
        var icon = StaThread.Run(() => ShellIcons.Load(@"shell:AppsFolder\Microsoft.Windows.Explorer", 48));

        Assert.NotNull(icon);
    }

    [Fact]
    public void 無いアプリのアイコンは_得られない()
    {
        Assert.Null(StaThread.Run(() => ShellIcons.Load("sode.tests.no-such-app", 48)));
    }
}
