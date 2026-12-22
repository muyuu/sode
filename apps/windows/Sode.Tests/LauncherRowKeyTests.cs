using System.Windows.Input;

namespace Sode.Tests;

public class LauncherRowKeyTests
{
    [Theory]
    [InlineData(Key.D1, 0)]
    [InlineData(Key.D9, 8)]
    [InlineData(Key.NumPad1, 0)]
    [InlineData(Key.NumPad9, 8)]
    public void Ctrl_と_1_から_9_は_上から数えた行を指す(Key key, int index) =>
        Assert.Equal(index, LauncherRowKey.RowIndex(key, ModifierKeys.Control, isRepeat: false));

    [Theory]
    [InlineData(Key.D1, ModifierKeys.None)]
    [InlineData(Key.D1, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(Key.D1, ModifierKeys.Control | ModifierKeys.Alt)]
    [InlineData(Key.D0, ModifierKeys.Control)]
    [InlineData(Key.OemComma, ModifierKeys.Control)]
    public void ほかの修飾キーや_ほかのキーでは_行を指さない(Key key, ModifierKeys modifiers) =>
        Assert.Null(LauncherRowKey.RowIndex(key, modifiers, isRepeat: false));

    [Fact]
    public void 押し続けて繰り返されたキーでは_行を指さない() =>
        Assert.Null(LauncherRowKey.RowIndex(Key.D1, ModifierKeys.Control, isRepeat: true));

    [Theory]
    [InlineData(0, "1")]
    [InlineData(8, "9")]
    [InlineData(9, null)]
    public void 行に添える数字は_1_から_9_で_10_行目からは無い(int index, string? label) =>
        Assert.Equal(label, LauncherRowKey.Label(index));
}
