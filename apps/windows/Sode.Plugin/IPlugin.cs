using System.Windows;

namespace Sode.Plugin;

/// <summary>
/// ランチャーに候補を並べ、確定された候補を実行する機能。
/// </summary>
/// <remarks>
/// どのメンバーも、UI のスレッドで呼ばれる。
/// </remarks>
public interface IPlugin
{
    /// <summary>
    /// ほかのプラグインと重ならない名前。<c>:</c> は使えない。
    /// </summary>
    /// <remarks>
    /// 設定と、候補を確定した記録は、この値に結び付く。変えると、どちらも引き継がれない。
    /// </remarks>
    string Id { get; }

    /// <summary>
    /// 設定のウインドウの一覧に見せる名前。
    /// </summary>
    string Title { get; }

    /// <summary>
    /// 働き始める。ほかの操作より先に、1 度だけ呼ばれる。
    /// </summary>
    /// <remarks>
    /// 候補は <paramref name="host"/> に渡す。戻った後に渡しても、何度渡し直してもよい。
    /// </remarks>
    void Start(IPluginHost host);

    /// <summary>
    /// ランチャーが出るたびに、出る直前に呼ばれる。ランチャーは、戻るまで出ない。
    /// </summary>
    void LauncherWillOpen()
    {
    }

    /// <summary>
    /// 確定された候補を実行する。ランチャーは、もう閉じている。
    /// </summary>
    /// <param name="item">前に渡した候補。渡し直して、今は無くなっていることもある。</param>
    /// <exception cref="PluginFailureException">実行できない。理由は sode が表示する。</exception>
    Task RunAsync(PluginItem item);

    /// <summary>
    /// 設定のウインドウに出す欄を作る。設定が無いときは <c>null</c>。<see cref="Start"/> の後に呼ばれる。
    /// </summary>
    UIElement? MakeSettingsView() => null;
}
