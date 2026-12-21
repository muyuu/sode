using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class FolderCheckTests
{
    [Fact]
    public void フォルダには問題が無い()
    {
        using var directory = new TemporaryStore();

        Assert.Null(FolderCheck.Problem(directory.Directory));
    }

    [Fact]
    public void 無いパスは_見つからない()
    {
        using var directory = new TemporaryStore();

        Assert.Equal(FolderProblem.NotFound, FolderCheck.Problem(Path.Combine(directory.Directory, "missing")));
    }

    [Fact]
    public void ファイルのパスは_フォルダでない()
    {
        using var directory = new TemporaryStore();
        var file = Path.Combine(directory.Directory, "note.txt");
        File.WriteAllText(file, "x");

        Assert.Equal(FolderProblem.NotFolder, FolderCheck.Problem(file));
    }
}
