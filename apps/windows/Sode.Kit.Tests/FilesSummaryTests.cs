namespace Sode.Kit.Tests;

public class FilesSummaryTests
{
    [Fact]
    public void ファイルは_フォルダを除いた名前を見せる()
    {
        Assert.Equal(new FilesSummary("report.pdf", 1), FilesSummary.Of([@"C:\Users\me\report.pdf"]));
    }

    [Fact]
    public void 複数のファイルは_名前を並べ_件数を持つ()
    {
        Assert.Equal(
            new FilesSummary("a.txt、photos、b.png", 3),
            FilesSummary.Of([@"C:\a.txt", @"C:\photos\", @"\\server\share\b.png"]));
    }

    [Fact]
    public void ドライブのルートは_パスのまま見せる()
    {
        Assert.Equal(new FilesSummary(@"C:\", 1), FilesSummary.Of([@"C:\"]));
    }

    [Fact]
    public void たくさんのファイルでも_見せる名前は_先頭の_300_文字までにする()
    {
        var summary = FilesSummary.Of([.. Enumerable.Range(0, 1000).Select(i => $@"C:\file-{i}.txt")]);

        Assert.Equal(300, summary.Line.Length);
        Assert.StartsWith("file-0.txt、file-1.txt、", summary.Line);
        Assert.Equal(1000, summary.Count);
    }
}
