namespace Sode.Kit.Tests;

public class StartupSettingTests
{
    private const string Executable = @"C:\Tools\sode app\Sode.exe";
    private const string Command = "\"C:\\Tools\\sode app\\Sode.exe\" --startup";

    private sealed class FakeRegistration : IStartupRegistration
    {
        private string? _command;

        /// <summary>
        /// <c>true</c> の間は、書き込みに失敗する。
        /// </summary>
        public bool IsReadOnly { get; set; }

        /// <summary>
        /// <c>true</c> の間は、読み取りに失敗する。
        /// </summary>
        public bool IsUnreadable { get; set; }

        public int WriteCount { get; private set; }

        public string? Command
        {
            get => IsUnreadable ? throw new UnauthorizedAccessException("読めない") : _command;
            set => _command = value;
        }

        public byte[]? Approval { get; set; }

        public void Register(string command) => Write(command);

        public void Unregister() => Write(null);

        private void Write(string? command)
        {
            if (IsReadOnly)
            {
                throw new UnauthorizedAccessException("書けない");
            }

            _command = command;
            WriteCount++;
        }
    }

    [Fact]
    public void 最初はオフ()
    {
        var setting = new StartupSetting(new FakeRegistration(), Executable);

        Assert.Equal(StartupState.Off, setting.State);
    }

    [Fact]
    public void オンにすると_引用符で囲んだパスと引数が登録され_オフにすると消える()
    {
        var registration = new FakeRegistration();
        var setting = new StartupSetting(registration, Executable);

        Assert.Null(setting.SetEnabled(true));
        Assert.Equal(Command, registration.Command);
        Assert.Equal(StartupState.On, setting.State);

        Assert.Null(setting.SetEnabled(false));
        Assert.Null(registration.Command);
        Assert.Equal(StartupState.Off, setting.State);
    }

    [Theory]
    [InlineData((byte)0x02, StartupState.On)]
    [InlineData((byte)0x06, StartupState.On)]
    [InlineData((byte)0x03, StartupState.DisabledInWindows)]
    [InlineData((byte)0x07, StartupState.DisabledInWindows)]
    public void スタートアップ_アプリでの有効と無効が_状態に反映される(byte first, StartupState expected)
    {
        var registration = new FakeRegistration { Command = Command };
        var setting = new StartupSetting(registration, Executable);

        registration.Approval = [first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

        Assert.Equal(expected, setting.State);
    }

    [Fact]
    public void 無効の記録だけが残っていて_登録が無いときは_オフ()
    {
        var registration = new FakeRegistration { Approval = [3, 0, 0, 0] };
        var setting = new StartupSetting(registration, Executable);

        Assert.Equal(StartupState.Off, setting.State);

        setting.SetEnabled(true);
        Assert.Equal(StartupState.DisabledInWindows, setting.State);
    }

    [Fact]
    public void 記録が空のときは_有効として扱う()
    {
        var registration = new FakeRegistration { Command = Command, Approval = [] };

        Assert.Equal(StartupState.On, new StartupSetting(registration, Executable).State);
    }

    [Fact]
    public void 変えられないときは_理由が分かり_状態は変わらない()
    {
        var registration = new FakeRegistration { IsReadOnly = true };
        var setting = new StartupSetting(registration, Executable);

        Assert.Equal(new StartupProblem.Failed("書けない"), setting.SetEnabled(true));
        Assert.Equal(StartupState.Off, setting.State);

        registration.Command = Command;
        Assert.Equal(new StartupProblem.Failed("書けない"), setting.SetEnabled(false));
        Assert.Equal(StartupState.On, setting.State);
    }

    [Fact]
    public void 登録できる長さを超えるパスは_登録しない()
    {
        var registration = new FakeRegistration();
        var setting = new StartupSetting(registration, @"C:\" + new string('a', 250) + @"\Sode.exe");

        Assert.Equal(new StartupProblem.PathTooLong(), setting.SetEnabled(true));

        Assert.Equal(0, registration.WriteCount);
    }

    [Fact]
    public void 登録を読めないときは_オフになり_直すこともできない()
    {
        var setting = new StartupSetting(new FakeRegistration { IsUnreadable = true }, Executable);

        Assert.Equal(StartupState.Off, setting.State);
        Assert.Equal(new StartupProblem.Failed("読めない"), setting.Repair());
    }

    [Fact]
    public void 実行ファイルを移した後に直すと_今の場所が登録される()
    {
        var registration = new FakeRegistration { Command = "\"C:\\Old\\Sode.exe\" --startup" };
        var setting = new StartupSetting(registration, Executable);
        Assert.Equal(StartupState.Off, setting.State);

        Assert.Null(setting.Repair());

        Assert.Equal(Command, registration.Command);
        Assert.Equal(StartupState.On, setting.State);
    }

    [Fact]
    public void 直しても_無効にされていたものは_無効のまま()
    {
        var registration = new FakeRegistration
        {
            Command = "\"C:\\Old\\Sode.exe\" --startup",
            Approval = [3, 0, 0, 0],
        };
        var setting = new StartupSetting(registration, Executable);

        setting.Repair();

        Assert.Equal(StartupState.DisabledInWindows, setting.State);
    }

    [Fact]
    public void 登録が無いときと_今の場所が登録されているときは_直さない()
    {
        var registration = new FakeRegistration();
        var setting = new StartupSetting(registration, Executable);

        Assert.Null(setting.Repair());
        Assert.Null(registration.Command);

        registration.Command = Command.ToUpperInvariant();
        Assert.Null(setting.Repair());
        Assert.Equal(0, registration.WriteCount);
    }
}
