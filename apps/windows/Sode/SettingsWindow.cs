using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 設定のウインドウ。
/// </summary>
/// <remarks>
/// 閉じても破棄されず、隠れるだけ。アプリが終わるまで、同じものを出し直す。
/// </remarks>
internal sealed class SettingsWindow : Window
{
    public SettingsWindow(HotKeySetting hotKey, AppFolderSetting appFolders)
    {
        Title = "sode の設定";
        Width = 600;
        Height = 520;
        MinWidth = 420;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontSize = 14;

        var sections = new StackPanel { Margin = new Thickness(20) };
        sections.Children.Add(new HotKeySection(hotKey) { Margin = new Thickness(0, 0, 0, 28) });
        sections.Children.Add(new AppFolderSection(appFolders));

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = sections,
        };
    }

    /// <summary>
    /// ウインドウを出して、前面にする。出ているときは、前面にするだけ。
    /// </summary>
    public void ShowSettings()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();

        base.OnClosing(e);
    }
}
