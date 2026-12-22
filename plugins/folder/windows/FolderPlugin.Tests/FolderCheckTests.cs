namespace Sode.Plugins.Tests;

public class FolderCheckTests
{
    [Fact]
    public void フォルダには問題が無い()
    {
        using var directory = new TemporaryFolder();

        Assert.Null(FolderCheck.Problem(directory.FullPath));
    }

    [Fact]
    public void 無いパスは_見つからない()
    {
        using var directory = new TemporaryFolder();

        Assert.Equal(FolderProblem.NotFound, FolderCheck.Problem(Path.Combine(directory.FullPath, "missing")));
    }

    [Fact]
    public void ファイルのパスは_フォルダでない()
    {
        using var directory = new TemporaryFolder();
        var file = Path.Combine(directory.FullPath, "note.txt");
        File.WriteAllText(file, "x");

        Assert.Equal(FolderProblem.NotFolder, FolderCheck.Problem(file));
    }
}
