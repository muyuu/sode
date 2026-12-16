using System.Runtime.InteropServices;

namespace Sode.Tests;

public class PasteKeystrokeTests
{
    [Fact]
    public void 入力の構造体は_Windows_が期待する大きさ()
    {
        // 大きさが違うと、SendInput は何も送らずに失敗する。
        var expected = IntPtr.Size == 8 ? 40 : 28;

        Assert.Equal(expected, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    [Fact]
    public void Ctrl_を押している間に_V_を押して離す()
    {
        var inputs = PasteKeystroke.Inputs();

        Assert.Equal(
            new[]
            {
                (NativeMethods.VK_CONTROL, 0u),
                (NativeMethods.VK_V, 0u),
                (NativeMethods.VK_V, NativeMethods.KEYEVENTF_KEYUP),
                (NativeMethods.VK_CONTROL, NativeMethods.KEYEVENTF_KEYUP),
            },
            inputs.Select(input => (input.Data.Keyboard.VirtualKey, input.Data.Keyboard.Flags)).ToArray());
        Assert.All(inputs, input => Assert.Equal(NativeMethods.INPUT_KEYBOARD, input.Type));
    }
}
