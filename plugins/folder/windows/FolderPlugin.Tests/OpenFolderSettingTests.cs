namespace Sode.Plugins.Tests;

public class OpenFolderSettingTests
{
    private static readonly string[] Defaults = [@"C:\Users\someone\Downloads", @"C:\Users\someone\Desktop"];

    private sealed class Fixture
    {
        public FakeHost Host { get; } = new();

        public OpenFolderSetting Setting { get; }

        public int ChangeCount { get; private set; }

        public Fixture()
        {
            Setting = Open();
            Setting.Changed += () => ChangeCount++;
        }

        public OpenFolderSetting Open() => new(Host, Defaults);

        public string[] Reopened => [.. Open().Folders];
    }

    [Fact]
    public void 保存が無いときは_既定のフォルダを並べる()
    {
        var fixture = new Fixture();

        Assert.Equal(Defaults, fixture.Setting.Folders);
    }

    [Fact]
    public void 空の登録を保存したら_空のまま読む()
    {
        var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(Defaults[0]));
        Assert.True(fixture.Setting.Remove(Defaults[1]));

        Assert.Empty(fixture.Setting.Folders);
        Assert.Empty(fixture.Reopened);
    }

    [Fact]
    public void 追加したフォルダは末尾に並び_保存される()
    {
        var fixture = new Fixture();

        Assert.True(fixture.Setting.Add(@"D:\Projects"));

        string[] expected = [.. Defaults, @"D:\Projects"];
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
        Assert.Equal(1, fixture.ChangeCount);
    }

    [Theory]
    [InlineData(@"C:\Users\someone\Downloads")]
    [InlineData(@"c:\users\someone\downloads")]
    [InlineData(@"C:\Users\someone\Downloads\")]
    [InlineData(@"C:\Users\someone\Desktop\..\Downloads")]
    public void 登録済みのフォルダは_書き方が違っても_もう一度追加しても増えない(string again)
    {
        var fixture = new Fixture();

        Assert.True(fixture.Setting.Add(again));

        Assert.Equal(Defaults, fixture.Setting.Folders);
        Assert.Equal(0, fixture.ChangeCount);
    }

    [Fact]
    public void 削除すると登録から外れ_保存される()
    {
        var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(@"c:\users\someone\downloads\"));

        string[] expected = [Defaults[1]];
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
        Assert.Equal(1, fixture.ChangeCount);
    }

    [Fact]
    public void 登録されていないフォルダの削除では_変わったことを知らせない()
    {
        var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(@"D:\Projects"));

        Assert.Equal(Defaults, fixture.Setting.Folders);
        Assert.Equal(0, fixture.ChangeCount);
    }

    [Fact]
    public void 保存できなくても_変更は効き_falseを返す()
    {
        var fixture = new Fixture();
        fixture.Host.FailsToSave = true;

        Assert.False(fixture.Setting.Add(@"D:\Projects"));

        Assert.Equal([.. Defaults, @"D:\Projects"], fixture.Setting.Folders);
    }

    [Theory]
    [InlineData("\"C:\\\\Tools\"")]
    [InlineData("[1, 2]")]
    [InlineData("null")]
    public void 保存された値が読めないときは_既定のフォルダを並べる(string json)
    {
        var fixture = new Fixture();
        fixture.Host.SetJson("folders", json);

        Assert.Equal(Defaults, fixture.Setting.Folders);
    }

    [Fact]
    public void 空のパスは_読み飛ばす()
    {
        var fixture = new Fixture();
        fixture.Host.SetJson("folders", """["C:\\Tools", " ", null]""");

        Assert.Equal(new[] { @"C:\Tools" }, fixture.Setting.Folders);
    }
}
