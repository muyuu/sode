namespace Sode.Kit.Tests;

public class HotKeyTests
{
    private static string Display(HotKeyModifiers modifiers, int virtualKey, char? typed = null) =>
        new HotKey(modifiers, virtualKey).ToDisplayString(_ => typed);

    [Fact]
    public void 既定は_Alt_Space()
    {
        Assert.Equal("Alt+Space", HotKey.Standard.ToDisplayString(_ => null));
        Assert.Null(HotKey.Standard.Problem);
    }

    [Theory]
    [InlineData(HotKeyModifiers.Alt)]
    [InlineData(HotKeyModifiers.Control)]
    [InlineData(HotKeyModifiers.Windows)]
    [InlineData(HotKeyModifiers.Control | HotKeyModifiers.Shift)]
    public void Shift_のほかの修飾キーを含む組み合わせは_ホットキーにできる(HotKeyModifiers modifiers)
    {
        Assert.Null(new HotKey(modifiers, 'K').Problem);
    }

    [Fact]
    public void 修飾キーの無い組み合わせと_Shift_だけの組み合わせは_ホットキーにできない()
    {
        Assert.Equal(HotKeyProblem.NoModifier, new HotKey(HotKeyModifiers.None, 'K').Problem);
        Assert.Equal(HotKeyProblem.ShiftOnly, new HotKey(HotKeyModifiers.Shift, 'K').Problem);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x11)]
    [InlineData(0x5B)]
    [InlineData(0xA4)]
    [InlineData(0x1000)]
    public void 修飾キーだけの組み合わせと_キーでない値は_ホットキーにできない(int virtualKey)
    {
        Assert.Equal(HotKeyProblem.NoKey, new HotKey(HotKeyModifiers.Alt, virtualKey).Problem);
    }

    [Fact]
    public void 修飾キーは_決まった順に並べる()
    {
        var all = HotKeyModifiers.Shift | HotKeyModifiers.Alt | HotKeyModifiers.Control
            | HotKeyModifiers.Windows;

        Assert.Equal("Win+Ctrl+Alt+Shift+V", Display(all, 'V'));
    }

    [Theory]
    [InlineData('7', "Ctrl+7")]
    [InlineData(0x67, "Ctrl+テンキー 7")]
    [InlineData(0x70, "Ctrl+F1")]
    [InlineData(0x87, "Ctrl+F24")]
    [InlineData(0x26, "Ctrl+↑")]
    public void 文字を打たないキーと数字のキーは_配列によらない名前で表す(int virtualKey, string expected)
    {
        Assert.Equal(expected, Display(HotKeyModifiers.Control, virtualKey, typed: '?'));
    }

    [Fact]
    public void 記号のキーは_今の配列で打つ文字で表し_分からなければコードで表す()
    {
        Assert.Equal("Ctrl+;", Display(HotKeyModifiers.Control, 0xBA, typed: ';'));
        Assert.Equal("Ctrl+キー 0xBA", Display(HotKeyModifiers.Control, 0xBA));
        Assert.Equal("Ctrl+キー 0xBA", Display(HotKeyModifiers.Control, 0xBA, typed: '\t'));
    }
}
