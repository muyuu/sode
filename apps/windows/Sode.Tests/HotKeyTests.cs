using Sode.Kit;

namespace Sode.Tests;

public class HotKeyTests
{
    // どのアプリも使っていないはずの組み合わせ。
    private static readonly HotKey Unused = new(
        HotKeyModifiers.Control | HotKeyModifiers.Alt | HotKeyModifiers.Shift, 0x86);

    [Fact]
    public void 登録されている組み合わせは_外すまで_ほかからは登録できない()
    {
        var (first, whileUsed, afterRelease) = StaThread.Run(() =>
        {
            using var window = new MessageWindow();
            using var other = new MessageWindow();

            var registration = window.RegisterHotKey(Unused);
            using var second = other.RegisterHotKey(Unused);
            registration?.Dispose();
            using var third = other.RegisterHotKey(Unused);

            return (registration is not null, second is not null, third is not null);
        });

        Assert.True(first);
        Assert.False(whileUsed);
        Assert.True(afterRelease);
    }

    [Fact]
    public void 記号のキーは_今の配列で打つ文字で表す()
    {
        // VK_OEM_COMMA は、どの配列でも「,」のキー。
        Assert.Equal("Ctrl+,", KeyboardLayout.Describe(new HotKey(HotKeyModifiers.Control, 0xBC)));
    }
}
