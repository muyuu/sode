using Sode.Plugin;

namespace Sode.Kit;

/// <summary>
/// ランチャーから sode を終了する。
/// </summary>
/// <param name="quit">sode を終わらせる。終われないときは、理由を自分で見せて戻る。</param>
public sealed class QuitPlugin(Action quit) : IPlugin
{
    private const string CrossGlyph = "\uE711";

    public string Id => "sode";

    public string Title => "sode";

    public void Start(IPluginHost host) => host.SetItems(
    [
        new PluginItem(
            "quit", "sode を終了", ["sodeを終了する", "終了する", "Quit sode", "Exit sode"], null,
            new PluginIcon.Symbol(CrossGlyph)),
    ]);

    public Task RunAsync(PluginItem item)
    {
        quit();

        return Task.CompletedTask;
    }
}
