namespace Sode.Core.Tests;

public class NamesTests
{
    [Fact]
    public void 名前の並びを_入力で絞って_一致の強い順の位置で受け取る()
    {
        string[][] candidates = [["Xcode"], ["カレンダー", "Calendar"], ["Console"]];

        Assert.Equal(new ulong[] { 2, 0 }, SodeCore.RankByName("co", candidates));
        Assert.Equal(new ulong[] { 1 }, SodeCore.RankByName("カレ", candidates));
        Assert.Empty(SodeCore.RankByName("", candidates));
    }
}
