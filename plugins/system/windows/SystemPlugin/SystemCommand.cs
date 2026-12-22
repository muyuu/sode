namespace Sode.Plugins;

/// <summary>
/// ランチャーから行える OS の操作。同じ強さで一致したときは、この順に並ぶ。
/// </summary>
internal enum SystemCommand
{
    Sleep,
    LockScreen,
    LogOut,
    Restart,
    ShutDown,
    ToggleMute,
}

internal static class SystemCommandExtensions
{
    /// <summary>
    /// 確定した記録に使う識別子。変えると、記録が引き継がれない。
    /// </summary>
    public static string Id(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "sleep",
        SystemCommand.LockScreen => "lock-screen",
        SystemCommand.LogOut => "log-out",
        SystemCommand.Restart => "restart",
        SystemCommand.ShutDown => "shut-down",
        SystemCommand.ToggleMute => "toggle-mute",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>一覧に見せる名前。</summary>
    public static string Name(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "スリープ",
        SystemCommand.LockScreen => "ロック",
        SystemCommand.LogOut => "サインアウト",
        SystemCommand.Restart => "再起動",
        SystemCommand.ShutDown => "シャットダウン",
        SystemCommand.ToggleMute => "ミュートの切り替え",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>
    /// <see cref="Name"/> のほかに、絞り込みで一致させる名前。macOS での呼び方も入れる。
    /// </summary>
    public static IReadOnlyList<string> OtherNames(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => ["Sleep"],
        SystemCommand.LockScreen => ["画面をロック", "Lock Screen", "Lock"],
        SystemCommand.LogOut => ["ログアウト", "Log Out", "Logout", "Sign Out"],
        SystemCommand.Restart => ["Restart"],
        SystemCommand.ShutDown => ["Shut Down", "Shutdown"],
        SystemCommand.ToggleMute => ["ミュート", "ミュート解除", "Mute", "Unmute"],
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>
    /// Segoe MDL2 Assets の絵。
    /// </summary>
    public static string Glyph(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "\uE708", // 月
        SystemCommand.LockScreen => "\uE72E", // 錠
        SystemCommand.LogOut => "\uE77B", // 人
        SystemCommand.Restart => "\uE72C", // 回る矢印
        SystemCommand.ShutDown => "\uE7E8", // 電源
        SystemCommand.ToggleMute => "\uE74F", // 音を切ったスピーカー
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };
}
