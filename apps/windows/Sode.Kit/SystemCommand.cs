using Sode.Core;

namespace Sode.Kit;

public static class SystemCommandExtensions
{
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
}
