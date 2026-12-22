namespace Sode.Plugin;

/// <summary>
/// プラグインから見た sode。
/// </summary>
public interface IPluginHost
{
    /// <summary>
    /// このプラグインだけの設定。
    /// </summary>
    IPluginSettings Settings { get; }

    /// <summary>
    /// このプラグインの候補を <paramref name="items"/> に置き換える。同じ強さで一致した候補は、
    /// <paramref name="items"/> の順に並ぶ。
    /// </summary>
    /// <remarks>
    /// ランチャーが出ているときは、次に入力が変わったときから並ぶ。どのスレッドからでも呼べる。
    /// </remarks>
    void SetItems(IReadOnlyList<PluginItem> items);
}
