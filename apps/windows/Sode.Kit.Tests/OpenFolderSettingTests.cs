using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class OpenFolderSettingTests
{
    private static readonly string[] Defaults = [@"C:\Users\someone\Downloads", @"C:\Users\someone\Desktop"];

    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _directory = new();

        public string SettingsPath => Path.Combine(_directory.Directory, "settings.json");

        public OpenFolderSetting Setting { get; }

        public int ChangeCount { get; private set; }

        public Fixture()
        {
            Setting = Open();
            Setting.Changed += () => ChangeCount++;
        }

        public OpenFolderSetting Open() => new(new SettingsStore(SettingsPath), Defaults);

        public string[] Reopened => [.. Open().Folders];

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    [Fact]
    public void 保存が無いときは_既定のフォルダを並べる()
    {
        using var fixture = new Fixture();

        Assert.Equal(Defaults, fixture.Setting.Folders);
    }

    [Fact]
    public void 空の登録を保存したら_空のまま読む()
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(Defaults[0]));
        Assert.True(fixture.Setting.Remove(Defaults[1]));

        Assert.Empty(fixture.Setting.Folders);
        Assert.Empty(fixture.Reopened);
    }

    [Fact]
    public void 追加したフォルダは末尾に並び_保存される()
    {
        using var fixture = new Fixture();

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
        using var fixture = new Fixture();

        Assert.True(fixture.Setting.Add(again));

        Assert.Equal(Defaults, fixture.Setting.Folders);
        Assert.Equal(0, fixture.ChangeCount);
    }

    [Fact]
    public void 削除すると登録から外れ_保存される()
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(@"c:\users\someone\downloads\"));

        string[] expected = [Defaults[1]];
        Assert.Equal(expected, fixture.Setting.Folders);
        Assert.Equal(expected, fixture.Reopened);
        Assert.Equal(1, fixture.ChangeCount);
    }

    [Fact]
    public void 登録されていないフォルダの削除では_変わったことを知らせない()
    {
        using var fixture = new Fixture();

        Assert.True(fixture.Setting.Remove(@"D:\Projects"));

        Assert.Equal(Defaults, fixture.Setting.Folders);
        Assert.Equal(0, fixture.ChangeCount);
    }

    [Fact]
    public void 保存できなくても_変更は効き_falseを返す()
    {
        using var directory = new TemporaryStore();
        var path = Path.Combine(directory.Directory, "settings.json");
        // 保存先と同じ名前のフォルダがあると、ファイルを置けない。
        Directory.CreateDirectory(path);
        var setting = new OpenFolderSetting(new SettingsStore(path), Defaults);

        Assert.False(setting.Add(@"D:\Projects"));

        Assert.Equal([.. Defaults, @"D:\Projects"], setting.Folders);
    }

    [Fact]
    public void アプリを探すフォルダとは別に保存する()
    {
        using var fixture = new Fixture();

        fixture.Setting.Add(@"D:\Projects");

        Assert.Empty(new SettingsStore(fixture.SettingsPath).Current.AppFolders);
    }
}
