namespace Sode.Plugins.Tests;

public class KnownAppNamesTests
{
    [Theory]
    [InlineData("Microsoft.ScreenSketch_8wekyb3d8bbwe!App", "Snipping Tool")]
    [InlineData("Microsoft.WindowsAlarms_8wekyb3d8bbwe!App", "Clock")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
    public void 識別子と違う名前のアプリは_表の名前を返す(string id, string expected)
    {
        Assert.Equal(new[] { expected }, KnownAppNames.Of(id));
    }

    [Fact]
    public void 大文字と小文字を区別しない()
    {
        Assert.Equal(new[] { "Snipping Tool" }, KnownAppNames.Of("microsoft.screensketch_8wekyb3d8bbwe!app"));
    }

    [Theory]
    [InlineData("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App")]
    [InlineData("Microsoft.ScreenSketchPro_8wekyb3d8bbwe!App")]
    [InlineData("")]
    public void 表に無いアプリでは_何も返さない(string id)
    {
        Assert.Empty(KnownAppNames.Of(id));
    }
}
