using System.Diagnostics;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class AppFolderScanTests
{
    /// <summary>
    /// 捨てるときに消える、テスト用のフォルダ。
    /// </summary>
    private sealed class Folder : IDisposable
    {
        private readonly TemporaryStore _directory = new();

        public string Root => _directory.Directory;

        /// <summary>
        /// <paramref name="relativePath"/> に空のファイルを作って、そのフル パスを返す。
        /// </summary>
        public string Touch(string relativePath)
        {
            var path = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);

            return path;
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    private static IReadOnlyList<InstalledApp> Scan(params AppFolder[] folders) =>
        AppFolderScan.Apps(folders, _ => null);

    private static string[] Names(IEnumerable<InstalledApp> apps) => [.. apps.Select(app => app.Name)];

    [Fact]
    public void 実行ファイルとショートカットだけを_拡張子を除いた名前で並べる()
    {
        using var folder = new Folder();
        var tool = folder.Touch("tool.exe");
        var editor = folder.Touch("My Editor.LNK");
        folder.Touch("readme.txt");
        folder.Touch("script.bat");
        folder.Touch("exe");

        var apps = Scan(new AppFolder(folder.Root, false));

        Assert.Equal(new[] { "My Editor", "tool" }, Names(apps));
        Assert.Equal(new[] { editor, tool }, apps.Select(app => app.Id).ToArray());
    }

    [Fact]
    public void 実行ファイルは_それ自身が起動するもの()
    {
        using var folder = new Folder();
        var tool = folder.Touch("tool.exe");

        var apps = Scan(new AppFolder(folder.Root, false));

        Assert.Equal(tool, Assert.Single(apps).Target);
    }

    [Fact]
    public void ショートカットが起動するものは_渡された手段で調べる()
    {
        using var folder = new Folder();
        var known = folder.Touch("known.lnk");
        folder.Touch("unknown.lnk");

        var apps = AppFolderScan.Apps(
            [new AppFolder(folder.Root, false)],
            shortcut => shortcut == known ? @"C:\Program Files\Known\known.exe" : null);

        Assert.Equal(
            new[] { @"C:\Program Files\Known\known.exe", null },
            apps.Select(app => app.Target).ToArray());
    }

    [Fact]
    public void 下の階層を探さないフォルダでは_直下だけを見る()
    {
        using var folder = new Folder();
        folder.Touch("top.exe");
        folder.Touch(@"sub\nested.exe");

        var apps = Scan(new AppFolder(folder.Root, false));

        Assert.Equal(new[] { "top" }, Names(apps));
    }

    [Fact]
    public void 下の階層も探すフォルダでは_上限の深さまで見る()
    {
        using var folder = new Folder();
        folder.Touch("depth0.exe");
        folder.Touch(@"1\depth1.exe");
        folder.Touch(@"1\2\3\depth3.exe");
        folder.Touch(@"1\2\3\4\depth4.exe");

        var apps = Scan(new AppFolder(folder.Root, true));

        Assert.Equal(3, AppFolderScan.MaxDepth);
        Assert.Equal(new[] { "depth0", "depth1", "depth3" }, Names(apps).Order().ToArray());
    }

    [Fact]
    public void 無いフォルダは飛ばして_他のフォルダのものを並べる()
    {
        using var folder = new Folder();
        folder.Touch("tool.exe");
        var missing = Path.Combine(folder.Root, "missing");

        var apps = Scan(new AppFolder(missing, true), new AppFolder(folder.Root, false));

        Assert.Equal(new[] { "tool" }, Names(apps));
    }

    [Fact]
    public void フォルダの順に並び_その中ではパスの順に並ぶ()
    {
        using var first = new Folder();
        using var second = new Folder();
        first.Touch("b.exe");
        first.Touch("A.exe");
        second.Touch("0.exe");

        var apps = Scan(new AppFolder(first.Root, false), new AppFolder(second.Root, false));

        Assert.Equal(new[] { "A", "b", "0" }, Names(apps));
    }

    [Fact]
    public void リンクのフォルダの中は探さない()
    {
        using var folder = new Folder();
        folder.Touch(@"sub\tool.exe");
        // 上の階層を指すリンク。たどると、同じところを回り続ける。
        var link = Path.Combine(folder.Root, "sub", "loop");
        MakeJunction(link, folder.Root);

        try
        {
            var apps = Scan(new AppFolder(folder.Root, true));

            Assert.Equal(new[] { "tool" }, Names(apps));
        }
        finally
        {
            // ジャンクションの残ったフォルダは、中身ごとの削除に失敗する。
            Directory.Delete(link);
        }
    }

    [Fact]
    public void あるフォルダは読め_無いフォルダとファイルは読めない()
    {
        using var folder = new Folder();
        var file = folder.Touch("tool.exe");

        Assert.True(AppFolderScan.CanRead(folder.Root));
        Assert.False(AppFolderScan.CanRead(Path.Combine(folder.Root, "missing")));
        Assert.False(AppFolderScan.CanRead(file));
    }

    // ジャンクションは、シンボリック リンクと違って、管理者でなくても作れる。
    private static void MakeJunction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", link, target },
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint));
    }
}
