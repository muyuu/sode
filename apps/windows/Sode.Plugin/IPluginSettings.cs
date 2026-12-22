using System.Diagnostics.CodeAnalysis;

namespace Sode.Plugin;

/// <summary>
/// 1 つのプラグインの設定の保存先。
/// </summary>
/// <remarks>
/// 値は JSON にできるものだけ。別の環境に持っていっても意味の変わらないものを入れる。
/// 読むのはどのスレッドからでもよいが、保存するのは UI のスレッドから。
/// </remarks>
public interface IPluginSettings
{
    /// <summary>
    /// <paramref name="key"/> に保存した値を読む。保存していないときと、<typeparamref name="T"/> として
    /// 読めないときは <c>false</c>。
    /// </summary>
    bool TryLoad<T>(string key, [NotNullWhen(true)] out T? value);

    /// <summary>
    /// <paramref name="value"/> を <paramref name="key"/> に保存する。保存できたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// ファイルに書けなかったときは、sode が終わるまでの間だけ、新しい値になる。
    /// JSON にできない値は保存せず、前の値が残る。
    /// </remarks>
    bool Save<T>(string key, T value);
}
