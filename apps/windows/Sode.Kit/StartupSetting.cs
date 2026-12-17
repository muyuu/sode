using System.Security;

namespace Sode.Kit;

/// <summary>
/// サインインしたときに起動するかの、今の状態。
/// </summary>
public enum StartupState
{
    /// <summary>起動しない。</summary>
    Off,

    /// <summary>起動する。</summary>
    On,

    /// <summary>登録はあるが、Windows の「スタートアップ アプリ」で無効にされていて、起動しない。</summary>
    DisabledInWindows,
}

/// <summary>
/// サインイン時に起動するかを変えられなかった理由。
/// </summary>
public abstract record StartupProblem
{
    private StartupProblem() { }

    /// <summary>実行ファイルのパスが、登録できる長さを超えている。</summary>
    public sealed record PathTooLong : StartupProblem;

    /// <summary>登録先を読み書きできない。<paramref name="Message"/> は原因の説明。</summary>
    public sealed record Failed(string Message) : StartupProblem;
}

/// <summary>
/// サインイン時に起動するものとしての、Windows への登録。
/// </summary>
/// <remarks>
/// 読み書きできないときは、<see cref="IOException"/>、<see cref="UnauthorizedAccessException"/>、
/// <see cref="SecurityException"/> のどれかを投げる。
/// </remarks>
public interface IStartupRegistration
{
    /// <summary>
    /// 登録されているコマンド ライン。登録が無いときは <c>null</c>。
    /// </summary>
    string? Command { get; }

    /// <summary>
    /// 「スタートアップ アプリ」での有効・無効を Windows が記録したデータ。記録が無いときは <c>null</c>。
    /// </summary>
    byte[]? Approval { get; }

    /// <summary>
    /// <paramref name="command"/> を登録する。登録があれば置き換える。
    /// </summary>
    void Register(string command);

    /// <summary>
    /// 登録を消す。無ければ何もしない。
    /// </summary>
    void Unregister();
}

/// <summary>
/// サインイン時に起動する設定。
/// </summary>
/// <remarks>
/// Windows の側でも変えられるので、状態を持たず、尋ねられるたびに登録を読む。
/// </remarks>
public sealed class StartupSetting
{
    /// <summary>
    /// サインイン時の起動だけに付ける、コマンド ラインの引数。
    /// </summary>
    public const string LaunchArgument = "--startup";

    // https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys
    private const int MaxCommandLength = 260;

    private readonly IStartupRegistration _registration;
    private readonly string _command;

    /// <param name="executablePath">起動する実行ファイルのフル パス。</param>
    public StartupSetting(IStartupRegistration registration, string executablePath)
    {
        _registration = registration;
        _command = $"\"{executablePath}\" {LaunchArgument}";
    }

    /// <summary>
    /// 今の状態。この実行ファイルでないものの登録と、読めない登録は、<see cref="StartupState.Off"/> になる。
    /// </summary>
    public StartupState State
    {
        get
        {
            try
            {
                if (!IsCurrent(_registration.Command))
                {
                    return StartupState.Off;
                }

                // 形式は公開されていない。先頭のバイトは、有効なら偶数（2、6）、無効なら奇数（3 など）になる。
                return _registration.Approval is [var first, ..] && first % 2 == 1
                    ? StartupState.DisabledInWindows
                    : StartupState.On;
            }
            catch (Exception error) when (IsAccessFailure(error))
            {
                return StartupState.Off;
            }
        }
    }

    /// <summary>
    /// サインイン時に起動するかを変える。変えられたら <c>null</c>。
    /// </summary>
    /// <remarks>
    /// Windows の「スタートアップ アプリ」で無効にされているものは、登録しても有効にならない。
    /// 変えた後の状態は、<see cref="State"/> で確かめる。
    /// </remarks>
    public StartupProblem? SetEnabled(bool enabled)
    {
        if (enabled && _command.Length > MaxCommandLength)
        {
            return new StartupProblem.PathTooLong();
        }

        try
        {
            if (enabled)
            {
                _registration.Register(_command);
            }
            else
            {
                _registration.Unregister();
            }

            return null;
        }
        catch (Exception error) when (IsAccessFailure(error))
        {
            return new StartupProblem.Failed(error.Message);
        }
    }

    /// <summary>
    /// 登録が別の場所の実行ファイルを指しているときに、この実行ファイルに直す。
    /// 登録が無いときは何もしない。直せなかったら、その理由を返す。
    /// </summary>
    public StartupProblem? Repair()
    {
        try
        {
            if (_registration.Command is not { } command || IsCurrent(command))
            {
                return null;
            }
        }
        catch (Exception error) when (IsAccessFailure(error))
        {
            return new StartupProblem.Failed(error.Message);
        }

        return SetEnabled(true);
    }

    private bool IsCurrent(string? command) =>
        string.Equals(command, _command, StringComparison.OrdinalIgnoreCase);

    private static bool IsAccessFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException;
}
