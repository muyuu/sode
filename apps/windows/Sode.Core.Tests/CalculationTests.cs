namespace Sode.Core.Tests;

public class CalculationTests
{
    [Fact]
    public void 式を計算すると_結果の数と_見せるための数を取得できる()
    {
        var exact = SodeCore.Calculate("1000 * 1.2345");
        Assert.Equal("1234.5", exact.Value);
        Assert.Equal("1,234.5", exact.Display);
        Assert.False(exact.IsRounded);

        var rounded = SodeCore.Calculate("1 / 3");
        Assert.Equal("0.3333333333", rounded.Value);
        Assert.True(rounded.IsRounded);
    }

    [Fact]
    public void 結果を出せない理由が_エラーの型で分かる()
    {
        Assert.Throws<CalculationException.NotAnExpression>(() => SodeCore.Calculate("42"));
        Assert.Throws<CalculationException.DivisionByZero>(() => SodeCore.Calculate("1 / 0"));
        Assert.Throws<CalculationException.OutOfRange>(
            () => SodeCore.Calculate("99999999999999999999 * 99999999999999999999"));
    }
}
