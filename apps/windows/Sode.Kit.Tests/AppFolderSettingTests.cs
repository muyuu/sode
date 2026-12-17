using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class AppFolderSettingTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _directory = new();

        public string SettingsPath => Path.Combine(_directory.Directory, "settings.json");

        public AppFolderSetting Setting { get; }

        public int ChangeCount { get; private set; }

        public Fixture()
        {
            Setting = new AppFolderSetting(new SettingsStore(SettingsPath));
            Setting.Changed += () => ChangeCount++;
        }

        public AppFolder[] Reopened => [.. new SettingsStore(SettingsPath).Current.AppFolders];

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    [Fact]
    public void 追加したフォルダは_下の階層を探さないものとして末尾に入り_保存される()
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Setting.Add(@"C:\Tools"));
        Assert.True(fixture.Setting.Add(@"D:\Apps"));

        var expected = new AppFolder[] { new(@"C:\Tools", false), new(@"D:\Apps", false) };
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
        Assert.Equal(2, fixture.ChangeCount);
    }

    [Theory]
    [InlineData(@"C:\Tools")]
    [InlineData(@"c:\tools")]
    [InlineData(@"C:\Tools\")]
    [InlineData(@"C:\Tools\Sub\..")]
    public void 登録済みのフォルダは_書き方が違っても_もう一度は入らない(string again)
    {
        using var fixture = new Fixture();
        fixture.Setting.Add(@"C:\Tools");

        fixture.Setting.Add(again);

        Assert.Equal(new AppFolder[] { new(@"C:\Tools", false) }, fixture.Setting.Folders);
        Assert.Equal(1, fixture.ChangeCount);
    }

    [Fact]
    public void ドライブの直下も登録できる()
    {
        using var fixture = new Fixture();

        fixture.Setting.Add(@"D:\");

        Assert.Equal(new AppFolder[] { new(@"D:\", false) }, fixture.Setting.Folders);
    }

    [Fact]
    public void 下の階層も探すかを変えられ_保存される()
    {
        using var fixture = new Fixture();
        fixture.Setting.Add(@"C:\Tools");
        fixture.Setting.Add(@"D:\Apps");

        Assert.True(fixture.Setting.SetIncludesSubfolders(@"d:\apps", true));

        var expected = new AppFolder[] { new(@"C:\Tools", false), new(@"D:\Apps", true) };
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
        Assert.Equal(3, fixture.ChangeCount);
    }

    [Fact]
    public void 削除したフォルダは_保存先からも消える()
    {
        using var fixture = new Fixture();
        fixture.Setting.Add(@"C:\Tools");
        fixture.Setting.Add(@"D:\Apps");

        Assert.True(fixture.Setting.Remove(@"C:\Tools"));

        var expected = new AppFolder[] { new(@"D:\Apps", false) };
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
    }

    [Fact]
    public void 何も変わらない操作では_変わったことを知らせない()
    {
        using var fixture = new Fixture();
        fixture.Setting.Add(@"C:\Tools");

        fixture.Setting.Remove(@"D:\Apps");
        fixture.Setting.SetIncludesSubfolders(@"C:\Tools", false);
        fixture.Setting.SetIncludesSubfolders(@"D:\Apps", true);

        Assert.Equal(new AppFolder[] { new(@"C:\Tools", false) }, fixture.Setting.Folders);
        Assert.Equal(1, fixture.ChangeCount);
    }
}
