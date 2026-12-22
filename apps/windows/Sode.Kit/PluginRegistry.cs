using Sode.Core;
using Sode.Plugin;

namespace Sode.Kit;

/// <summary>
/// 使うプラグインの名簿。プラグインの候補をランチャーに渡し、確定された候補を、渡したプラグインに実行させる。
/// </summary>
/// <remarks>
/// UI のスレッドから使う。
/// </remarks>
public sealed class PluginRegistry
{
    private readonly Launcher _launcher;
    private readonly PluginPreferences _preferences;

    /// <exception cref="ArgumentException"><see cref="IPlugin.Id"/> が重なっている。</exception>
    public PluginRegistry(IReadOnlyList<IPlugin> plugins, Launcher launcher, PluginPreferences preferences)
    {
        if (plugins.DistinctBy(plugin => plugin.Id).Count() != plugins.Count)
        {
            throw new ArgumentException("プラグインの Id が重なっている", nameof(plugins));
        }

        Plugins = plugins;
        _launcher = launcher;
        _preferences = preferences;
    }

    /// <summary>
    /// 同じ強さで一致した候補は、この順に並ぶ。
    /// </summary>
    public IReadOnlyList<IPlugin> Plugins { get; }

    /// <summary>
    /// すべてのプラグインを始める。1 度だけ呼ぶ。
    /// </summary>
    public void Start()
    {
        // ランチャーは、最初に候補を渡した順にプラグインを並べる。候補が届く順で並びが変わらないようにする。
        foreach (var plugin in Plugins)
        {
            _launcher.SetItems(plugin.Id, []);
        }

        foreach (var plugin in Plugins)
        {
            plugin.Start(new Host(plugin.Id, _launcher, _preferences.SettingsOf(plugin.Id)));
        }
    }

    /// <summary>
    /// ランチャーを出す直前に呼ぶ。
    /// </summary>
    public void LauncherWillOpen()
    {
        foreach (var plugin in Plugins)
        {
            plugin.LauncherWillOpen();
        }
    }

    /// <summary>
    /// <paramref name="pluginId"/> のプラグインに、<paramref name="item"/> を実行させる。
    /// </summary>
    /// <exception cref="PluginFailureException">プラグインが実行できなかった。</exception>
    public Task RunAsync(LauncherItem item, string pluginId) =>
        Plugins.Single(plugin => plugin.Id == pluginId).RunAsync(ToPluginItem(item));

    private sealed class Host(string pluginId, Launcher launcher, IPluginSettings settings) : IPluginHost
    {
        public IPluginSettings Settings { get; } = settings;

        public void SetItems(IReadOnlyList<PluginItem> items) =>
            launcher.SetItems(pluginId, [.. items.Select(ToLauncherItem)]);
    }

    private static LauncherItem ToLauncherItem(PluginItem item) => new(
        item.Id, item.Name, [.. item.OtherNames], item.Detail,
        item.Icon switch
        {
            PluginIcon.File file => new LauncherIcon.File(file.Path),
            PluginIcon.Folder folder => new LauncherIcon.Folder(folder.Path),
            PluginIcon.Symbol symbol => new LauncherIcon.Symbol(symbol.Name),
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        });

    private static PluginItem ToPluginItem(LauncherItem item) => new(
        item.Id, item.Name, item.OtherNames, item.Detail,
        item.Icon switch
        {
            LauncherIcon.File file => new PluginIcon.File(file.Path),
            LauncherIcon.Folder folder => new PluginIcon.Folder(folder.Path),
            LauncherIcon.Symbol symbol => new PluginIcon.Symbol(symbol.Name),
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        });
}
