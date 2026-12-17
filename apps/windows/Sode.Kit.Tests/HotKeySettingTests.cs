using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class HotKeySettingTests
{
    private const int Escape = 0x1B;

    private static readonly HotKey ControlK = new(HotKeyModifiers.Control, 'K');
    private static readonly HotKey ControlJ = new(HotKeyModifiers.Control, 'J');

    /// <summary>
    /// 登録の代わりに、効いている組み合わせを覚える。Windows と同じく、同じ組み合わせは二重に登録できない。
    /// </summary>
    private sealed class FakeKeyboard
    {
        public List<HotKey> Active { get; } = [];

        /// <summary>他のアプリが使っている組み合わせ。</summary>
        public HashSet<HotKey> UsedByOthers { get; } = [];

        public IDisposable? Register(HotKey hotKey)
        {
            if (UsedByOthers.Contains(hotKey) || Active.Contains(hotKey))
            {
                return null;
            }

            Active.Add(hotKey);
            return new Registration(() => Active.Remove(hotKey));
        }

        private sealed class Registration(Action release) : IDisposable
        {
            public void Dispose() => release();
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TemporaryStore _directory = new();

        public string SettingsPath => Path.Combine(_directory.Directory, "settings.json");

        public FakeKeyboard Keyboard { get; } = new();

        public HotKeySetting Setting { get; }

        public HotKeyRecorder Recorder { get; }

        public int ChangeCount { get; private set; }

        public Fixture()
        {
            Setting = new HotKeySetting(new SettingsStore(SettingsPath), Keyboard.Register);
            Setting.Changed += () => ChangeCount++;
            Recorder = new HotKeyRecorder(Setting);
        }

        public HotKey Reopened => new SettingsStore(SettingsPath).Current.HotKey;

        public void AssertActive(params HotKey[] expected)
        {
            Assert.Equal(expected, Keyboard.Active.ToArray());
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    [Fact]
    public void 最初は既定のホットキーで_効くようにするまで効かない()
    {
        using var fixture = new Fixture();

        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
        Assert.False(fixture.Setting.IsActive);

        Assert.True(fixture.Setting.Activate());
        Assert.True(fixture.Setting.Activate());

        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 変えたホットキーは_すぐに効き_前のものは効かなくなり_保存される()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();

        Assert.Null(fixture.Setting.Change(ControlK));

        Assert.Equal(ControlK, fixture.Setting.HotKey);
        Assert.Equal(ControlK, fixture.Reopened);
        Assert.Equal(1, fixture.ChangeCount);
        fixture.AssertActive(ControlK);
    }

    [Fact]
    public void ホットキーにできない組み合わせには変わらず_前のものが効いたまま()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();

        Assert.Equal(
            HotKeyProblem.NoModifier, fixture.Setting.Change(new HotKey(HotKeyModifiers.None, 'K')));

        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
        Assert.Equal(0, fixture.ChangeCount);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 登録できない組み合わせには変わらず_前のものが効いたまま()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        fixture.Keyboard.UsedByOthers.Add(ControlK);

        Assert.Equal(HotKeyProblem.NotRegistered, fixture.Setting.Change(ControlK));

        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
        Assert.Equal(HotKey.Standard, fixture.Reopened);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 今と同じ組み合わせには_何もせずに成功する()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();

        Assert.Null(fixture.Setting.Change(HotKey.Standard));

        Assert.Equal(0, fixture.ChangeCount);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 起動時に登録できなくても_設定は変わらず_ほかの組み合わせに変えられる()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.UsedByOthers.Add(HotKey.Standard);

        Assert.False(fixture.Setting.Activate());
        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);

        Assert.Null(fixture.Setting.Change(ControlK));
        fixture.AssertActive(ControlK);
    }

    [Fact]
    public void 保存できなくても_変えたホットキーは効き_保存できなかったことが分かる()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        // 保存先と同じ名前のフォルダがあると、ファイルを置けない。
        Directory.CreateDirectory(fixture.SettingsPath);

        Assert.Equal(HotKeyProblem.NotSaved, fixture.Setting.Change(ControlK));

        Assert.Equal(ControlK, fixture.Setting.HotKey);
        fixture.AssertActive(ControlK);
    }

    [Fact]
    public void 記録している間は_今のホットキーが効かない()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();

        fixture.Recorder.Start();
        Assert.True(fixture.Recorder.IsRecording);
        fixture.AssertActive();

        fixture.Recorder.Stop();
        Assert.False(fixture.Recorder.IsRecording);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 押した組み合わせは_離したときに設定に入り_記録が終わる()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        fixture.Recorder.Start();

        fixture.Recorder.Press(HotKeyModifiers.Control, 0x11);
        Assert.Null(fixture.Recorder.Pending);

        fixture.Recorder.Press(HotKeyModifiers.Control, 'K');
        Assert.Equal(ControlK, fixture.Recorder.Pending);
        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);

        // 修飾キーを先に離しても、組み合わせは変わらない。
        fixture.Recorder.Release(0x11);
        Assert.True(fixture.Recorder.IsRecording);

        fixture.Recorder.Release('K');
        Assert.False(fixture.Recorder.IsRecording);
        Assert.Null(fixture.Recorder.Problem);
        Assert.Equal(ControlK, fixture.Setting.HotKey);
        fixture.AssertActive(ControlK);
    }

    [Fact]
    public void 今と同じ組み合わせも_記録できる()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        fixture.Recorder.Start();

        fixture.Recorder.Press(HotKeyModifiers.Alt, 0x20);
        fixture.Recorder.Release(0x20);

        Assert.False(fixture.Recorder.IsRecording);
        Assert.Equal(0, fixture.ChangeCount);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 使えない組み合わせでは_理由が分かり_記録が続く()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.UsedByOthers.Add(ControlK);
        fixture.Setting.Activate();
        fixture.Recorder.Start();

        fixture.Recorder.Press(HotKeyModifiers.Shift, 'K');
        fixture.Recorder.Release('K');
        Assert.Equal(HotKeyProblem.ShiftOnly, fixture.Recorder.Problem);
        Assert.True(fixture.Recorder.IsRecording);

        fixture.Recorder.Press(HotKeyModifiers.Control, 'K');
        fixture.Recorder.Release('K');
        Assert.Equal(HotKeyProblem.NotRegistered, fixture.Recorder.Problem);
        Assert.True(fixture.Recorder.IsRecording);

        fixture.Recorder.Press(HotKeyModifiers.Control, 'J');
        fixture.Recorder.Release('J');
        Assert.Null(fixture.Recorder.Problem);
        fixture.AssertActive(ControlJ);
    }

    [Fact]
    public void Esc_で記録をやめると_前のホットキーが効く()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        fixture.Recorder.Start();
        fixture.Recorder.Press(HotKeyModifiers.Control, 'K');

        fixture.Recorder.Press(HotKeyModifiers.None, Escape);
        fixture.Recorder.Release('K');

        Assert.False(fixture.Recorder.IsRecording);
        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
        fixture.AssertActive(HotKey.Standard);
    }

    [Fact]
    public void 記録していないときに押したキーは_設定に入らない()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();

        fixture.Recorder.Press(HotKeyModifiers.Control, 'K');
        fixture.Recorder.Release('K');

        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
    }

    [Fact]
    public void 既定に戻せる()
    {
        using var fixture = new Fixture();
        fixture.Setting.Activate();
        fixture.Setting.Change(ControlK);

        fixture.Recorder.Reset();

        Assert.Null(fixture.Recorder.Problem);
        Assert.Equal(HotKey.Standard, fixture.Setting.HotKey);
        Assert.Equal(HotKey.Standard, fixture.Reopened);
        fixture.AssertActive(HotKey.Standard);
    }
}
