using System.ComponentModel;
using Sode.Plugin;

namespace Sode.Plugins;

/// <summary>
/// スリープや再起動などの OS の操作を並べ、行う。
/// </summary>
public sealed class SystemPlugin : IPlugin
{
    private static readonly SystemCommand[] Commands = Enum.GetValues<SystemCommand>();

    public string Id => "system";

    public string Title => "OS の操作";

    public void Start(IPluginHost host) => host.SetItems(
    [
        .. Commands.Select(command => new PluginItem(
            command.Id(), command.Name(), command.OtherNames(), null, new PluginIcon.Symbol(command.Glyph()))),
    ]);

    public Task RunAsync(PluginItem item)
    {
        var command = Commands.Single(command => command.Id() == item.Id);
        try
        {
            SystemControl.Perform(command);
            return Task.CompletedTask;
        }
        catch (Win32Exception error)
        {
            return Task.FromException(
                new PluginFailureException($"「{command.Name()}」を行えませんでした", error.Message, error));
        }
    }
}
