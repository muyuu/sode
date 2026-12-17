using System.Windows;
using System.Windows.Controls;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 設定のウインドウ。
/// </summary>
internal sealed class SettingsWindow : ResidentWindow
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
}
