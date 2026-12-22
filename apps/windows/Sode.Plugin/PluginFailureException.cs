namespace Sode.Plugin;

/// <summary>
/// 候補を実行できなかったこと。<see cref="Exception.Message"/> と <see cref="Reason"/> は、そのまま使う人に見せる。
/// </summary>
/// <param name="message">何ができなかったか。「「メモ帳」を開けませんでした」のような 1 文。</param>
/// <param name="reason">理由と、直し方。</param>
/// <param name="innerException">元になった例外。記録にだけ残り、使う人には見せない。</param>
public sealed class PluginFailureException(string message, string reason, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>
    /// 理由と、直し方。
    /// </summary>
    public string Reason { get; } = reason;
}
