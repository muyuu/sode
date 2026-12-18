namespace Sode.Kit;

/// <summary>
/// ランチャーから行える OS の操作。
/// </summary>
public enum SystemCommand
{
    Sleep,
    Lock,
    SignOut,
    Restart,
    ShutDown,

    /// <summary>今の出力デバイスの音を、切っていれば戻し、出ていれば切る。</summary>
    ToggleMute,
}

public static class SystemCommandExtensions
{
    /// <summary>一覧に見せる名前。</summary>
    public static string Name(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "スリープ",
        SystemCommand.Lock => "ロック",
        SystemCommand.SignOut => "サインアウト",
        SystemCommand.Restart => "再起動",
        SystemCommand.ShutDown => "シャットダウン",
        SystemCommand.ToggleMute => "ミュートの切り替え",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>絞り込みで一致させる名前。先頭は <see cref="Name"/>。</summary>
    internal static string[] Names(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => [command.Name(), "Sleep"],
        SystemCommand.Lock => [command.Name(), "Lock"],
        SystemCommand.SignOut => [command.Name(), "Sign Out", "ログアウト", "Log Out", "Logout"],
        SystemCommand.Restart => [command.Name(), "Restart"],
        SystemCommand.ShutDown => [command.Name(), "Shut Down", "Shutdown"],
        SystemCommand.ToggleMute => [command.Name(), "ミュート", "ミュート解除", "Mute", "Unmute"],
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>開いた記録に使う識別子。アプリの識別子（シェルの名前、パス）とは重ならない。</summary>
    internal static string UsageId(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "system:sleep",
        SystemCommand.Lock => "system:lock",
        SystemCommand.SignOut => "system:sign-out",
        SystemCommand.Restart => "system:restart",
        SystemCommand.ShutDown => "system:shut-down",
        SystemCommand.ToggleMute => "system:toggle-mute",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };
}
