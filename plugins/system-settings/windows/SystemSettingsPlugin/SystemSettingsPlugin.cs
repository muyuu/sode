using System.ComponentModel;
using System.Diagnostics;
using Sode.Plugin;

namespace Sode.Plugins;

/// <summary>
/// Windows の「設定」の項目を並べ、開く。
/// </summary>
public sealed class SystemSettingsPlugin : IPlugin
{
    private readonly Action<string> _open;

    public SystemSettingsPlugin()
        : this(uri => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose())
    {
    }

    /// <param name="open">URI を開く。開けないときは <see cref="Win32Exception"/> を投げる。</param>
    internal SystemSettingsPlugin(Action<string> open)
    {
        _open = open;
    }

    public string Id => "system-settings";

    public string Title => "OS の設定";

    public void Start(IPluginHost host) => host.SetItems(
    [
        .. SystemSettingsPane.All.Select(pane => new PluginItem(
            pane.Id, pane.Name, pane.OtherNames, "設定", new PluginIcon.Symbol("\uE713"))), // 歯車
    ]);

    public Task RunAsync(PluginItem item)
    {
        try
        {
            // 項目がその PC に無くても、「設定」は開き、失敗にならない。
            _open($"ms-settings:{item.Id}");
            return Task.CompletedTask;
        }
        catch (Win32Exception error)
        {
            return Task.FromException(
                new PluginFailureException($"「{item.Name}」を開けませんでした", error.Message, error));
        }
    }
}
