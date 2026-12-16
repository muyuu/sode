namespace Sode.Kit.Tests;

public class EntrySummaryTests
{
    [Fact]
    public void 一行のテキストは_そのまま見せる()
    {
        var summary = EntrySummary.Of("hello world");

        Assert.Equal("hello world", summary.Line);
        Assert.Equal(1, summary.LineCount);
    }

    [Fact]
    public void 複数行のテキストは_一行につなげ_行数を持つ()
    {
        var summary = EntrySummary.Of("first\nsecond\r\nthird");

        Assert.Equal("first second third", summary.Line);
        Assert.Equal(3, summary.LineCount);
    }

    [Fact]
    public void 字下げや連続した空白は_空白_1_つにまとめる()
    {
        var summary = EntrySummary.Of("  if x {\r\n\t\treturn　1\r\n  }");

        Assert.Equal("if x { return 1 }", summary.Line);
        Assert.Equal(3, summary.LineCount);
    }

    [Fact]
    public void 末尾の改行は_行として数えない()
    {
        Assert.Equal(1, EntrySummary.Of("a\n").LineCount);
        Assert.Equal(1, EntrySummary.Of("a\r\n").LineCount);
        Assert.Equal(3, EntrySummary.Of("a\n\nb\n\n").LineCount);
        Assert.Equal(3, EntrySummary.Of("a\r\n\r\nb\r\n\r\n").LineCount);
    }

    [Fact]
    public void 空白だけのテキストは_見せる文字が無い()
    {
        var summary = EntrySummary.Of(" \n\t");

        Assert.Equal("", summary.Line);
        Assert.Equal(1, summary.LineCount);
    }

    [Fact]
    public void 長いテキストは_先頭の_300_文字までを見せる()
    {
        var summary = EntrySummary.Of(new string('あ', 1000));

        Assert.Equal(new string('あ', 300), summary.Line);
    }

    [Fact]
    public void 絵文字は_途中で切らずに_1_文字として数える()
    {
        var family = "👨‍👩‍👧";

        var summary = EntrySummary.Of(string.Concat(Enumerable.Repeat(family, 400)));

        Assert.Equal(string.Concat(Enumerable.Repeat(family, 300)), summary.Line);
    }
}
