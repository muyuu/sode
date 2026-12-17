using System.IO;

namespace Sode.Tests;

public class ShellLinkTests
{
    [Fact]
    public void スタートメニューのショートカットから_起動する実行ファイルのフル_パスを読める()
    {
        var startMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        var shortcuts = Directory.GetFiles(startMenu, "*.lnk", SearchOption.AllDirectories);
        Assert.NotEmpty(shortcuts);

        var targets = StaThread.Run(
            () => shortcuts.Select(ShellLink.TargetOf).OfType<string>().ToList());

        Assert.NotEmpty(targets);
        Assert.All(targets, target => Assert.True(Path.IsPathFullyQualified(target), target));
        Assert.Contains(
            targets, target => target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target));
    }

    [Fact]
    public void ショートカットでないファイルと_無いファイルからは_何も読めない()
    {
        var notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var missing = Path.Combine(Path.GetTempPath(), "sode-tests-no-such-shortcut.lnk");

        Assert.Null(StaThread.Run(() => ShellLink.TargetOf(notepad)));
        Assert.Null(StaThread.Run(() => ShellLink.TargetOf(missing)));
    }
}
