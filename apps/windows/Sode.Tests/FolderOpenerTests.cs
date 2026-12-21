using System.IO;
using Sode.Kit;

namespace Sode.Tests;

public class FolderOpenerTests
{
    [Fact]
    public void 無いフォルダは_シェルに頼まず_理由を伝える()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"sode-{Guid.NewGuid()}");

        var error = Assert.Throws<FolderOpener.FolderProblemException>(() => FolderOpener.Open(missing));

        Assert.Equal(FolderProblem.NotFound, error.Problem);
    }

    [Fact]
    public void ファイルは_開かずに_理由を伝える()
    {
        var file = Path.GetTempFileName();
        try
        {
            var error = Assert.Throws<FolderOpener.FolderProblemException>(() => FolderOpener.Open(file));

            Assert.Equal(FolderProblem.NotFolder, error.Problem);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void 既定の開くフォルダは_ダウンロード_デスクトップ_ドキュメントのフル_パス()
    {
        var folders = KnownFolders.Everyday();

        Assert.Equal(3, folders.Count);
        Assert.All(folders, folder => Assert.True(Path.IsPathFullyQualified(folder), folder));
        Assert.EndsWith("Downloads", folders[0], StringComparison.OrdinalIgnoreCase);
    }
}
