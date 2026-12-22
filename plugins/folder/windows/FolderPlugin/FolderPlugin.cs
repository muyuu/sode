using System.ComponentModel;
using System.Windows;
using Sode.Plugin;

namespace Sode.Plugins;

/// <summary>
/// 登録したフォルダを並べ、エクスプローラーで開く。
/// </summary>
public sealed class FolderPlugin : IPlugin
{
    private readonly IReadOnlyList<string> _defaults;

    private OpenFolderSetting? _folders;

    public FolderPlugin()
        : this(KnownFolders.Everyday())
    {
    }

    /// <param name="defaults">登録を一度も変えていないときに並べるフォルダ。</param>
    internal FolderPlugin(IReadOnlyList<string> defaults)
    {
        _defaults = defaults;
    }

    public string Id => "folder";

    public string Title => "フォルダ";

    internal OpenFolderSetting? Folders => _folders;

    public void Start(IPluginHost host)
    {
        var folders = new OpenFolderSetting(host.Settings, _defaults);
        folders.Changed += () => host.SetItems([.. folders.Folders.Select(ItemOf)]);
        _folders = folders;

        host.SetItems([.. folders.Folders.Select(ItemOf)]);
    }

    public Task RunAsync(PluginItem item)
    {
        try
        {
            FolderOpener.Open(item.Id);
            return Task.CompletedTask;
        }
        catch (Exception error) when (error is FolderOpener.FolderProblemException or Win32Exception)
        {
            return Task.FromException(new PluginFailureException(
                $"「{item.Name}」を開けませんでした", $"{item.Id}\n\n{error.Message}", error));
        }
    }

    public UIElement? MakeSettingsView() => _folders is null ? null : new OpenFolderSection(_folders);

    /// <remarks>
    /// 見せる名前は、言語の設定によって変わる。英語の名前でも一致するよう、パスの名前も入れる。
    /// </remarks>
    private static PluginItem ItemOf(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));

        return new PluginItem(
            path, FolderNames.DisplayName(path), name.Length > 0 ? [name] : [], "フォルダ",
            new PluginIcon.Folder(path));
    }
}
