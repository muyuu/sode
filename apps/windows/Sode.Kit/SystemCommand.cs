namespace Sode.Kit;

/// <summary>
/// ランチャーから行える OS の操作。
/// </summary>
public enum SystemCommand
{
    Sleep,
}

public static class SystemCommandExtensions
{
    /// <summary>一覧に見せる名前。</summary>
    public static string Name(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "スリープ",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>絞り込みで一致させる名前。先頭は <see cref="Name"/>。</summary>
    internal static string[] Names(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => [command.Name(), "Sleep"],
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>開いた記録に使う識別子。アプリの識別子（シェルの名前、パス）とは重ならない。</summary>
    internal static string UsageId(this SystemCommand command) => command switch
    {
        SystemCommand.Sleep => "system:sleep",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };
}
