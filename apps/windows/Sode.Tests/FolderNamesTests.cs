using System.IO;

namespace Sode.Tests;

public class FolderNamesTests
{
    [Fact]
    public void 無いフォルダの名前は_パスの最後の名前()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"sode-{Guid.NewGuid()}");

        Assert.Equal(Path.GetFileName(missing), FolderNames.DisplayName(missing));
    }

    [Fact]
    public void ランチャーに渡す形は_登録した順に_パスと名前()
    {
        var first = Directory.CreateTempSubdirectory("sode-a-").FullName;
        var second = Directory.CreateTempSubdirectory("sode-b-").FullName;
        try
        {
            var folders = FolderNames.ToLauncherFolders([first, second]);

            Assert.Equal(new[] { first, second }, folders.Select(folder => folder.Path));
            Assert.Equal(Path.GetFileName(first), folders[0].Name);
        }
        finally
        {
            Directory.Delete(first);
            Directory.Delete(second);
        }
    }
}
