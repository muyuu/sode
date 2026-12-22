namespace Sode.Plugins.Tests;

public class FolderNamesTests
{
    [Fact]
    public void 無いフォルダの名前は_パスの最後の名前()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"sode-{Guid.NewGuid()}");

        Assert.Equal(Path.GetFileName(missing), FolderNames.DisplayName(missing));
    }
}
