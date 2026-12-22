using System.ComponentModel;
using System.Windows;
using Sode.Plugin;

namespace Sode.Plugins;

/// <summary>
/// この PC に入っているアプリを並べ、開く。
/// </summary>
public sealed class AppPlugin : IPlugin
{
    private readonly Func<IReadOnlyList<InstalledApp>> _scanStartMenu;

    private AppFolderSetting? _folders;
    private InstalledApps? _apps;

    public AppPlugin()
        : this(ShellApps.Scan)
    {
    }

    /// <param name="scanStartMenu">
    /// スタートメニューのアプリを探して返す。シングルスレッド アパートメントのスレッドで呼ばれる。
    /// </param>
    internal AppPlugin(Func<IReadOnlyList<InstalledApp>> scanStartMenu)
    {
        _scanStartMenu = scanStartMenu;
    }

    public string Id => "app";

    public string Title => "アプリ";

    internal AppFolderSetting? Folders => _folders;

    public void Start(IPluginHost host)
    {
        var folders = new AppFolderSetting(host.Settings);

        // スタートメニューのアプリを先に並べる。同じものがフォルダにもあるときに、こちらが残る。
        var apps = new InstalledApps(() => StaThread.Run<IReadOnlyList<InstalledApp>>(() =>
        [
            .. _scanStartMenu(),
            .. AppFolderScan.Apps(folders.Folders, ShellLink.TargetOf),
        ]));
        apps.Changed += () => host.SetItems([.. apps.Apps.Select(app => app.ToItem())]);

        // 探している途中で設定が変わると、その探索は前の設定で終わる。終わってから、もう一度探す。
        folders.Changed += () => apps.RefreshAsync().ContinueWith(_ => apps.Reload());

        _folders = folders;
        _apps = apps;

        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        apps.Reload();
    }

    public void LauncherWillOpen()
    {
        // 入れたばかりのアプリは、打ち終える頃には並ぶ。出すのを探し終わるまで待たせない。
        _apps?.Reload();
    }

    public Task RunAsync(PluginItem item)
    {
        try
        {
            ShellApps.Open(item.Id);
            return Task.CompletedTask;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return Task.FromException(
                new PluginFailureException($"「{item.Name}」を開けませんでした", error.Message, error));
        }
    }

    public UIElement? MakeSettingsView() => _folders is null ? null : new AppFolderSection(_folders);
}
