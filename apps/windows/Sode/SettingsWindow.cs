using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 設定のウインドウ。左の一覧で項目を選び、右にその項目の設定を出す。
/// </summary>
/// <remarks>
/// 選んだ項目は、ウインドウを閉じても、sode を終了するまで覚えておく。
/// </remarks>
internal sealed class SettingsWindow : ResidentWindow
{
    private readonly ListBox _paneList = new();
    private readonly List<UIElement> _panes = [];

    public SettingsWindow(
        HotKeySetting hotKey, AppFolderSetting appFolders, OpenFolderSetting openFolders, StartupSetting startup)
    {
        Title = "sode の設定";
        Width = 780;
        Height = 560;
        MinWidth = 560;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontSize = 14;

        var startupSection = new StartupSection(startup);
        // タスク マネージャーや Windows の設定で変えて、戻ってくることがある。
        Activated += (_, _) => startupSection.Refresh();

        var detail = new Grid();
        AddPane(detail, "一般", new HotKeySection(hotKey) { Margin = new Thickness(0, 0, 0, 28) }, startupSection);
        AddPane(
            detail, "アプリ", new AppFolderSection(appFolders) { Margin = new Thickness(0, 0, 0, 28) },
            new OpenFolderSection(openFolders));

        _paneList.Width = 200;
        _paneList.Margin = new Thickness(12, 12, 0, 12);
        _paneList.BorderThickness = new Thickness(0);
        _paneList.Background = Brushes.Transparent;
        _paneList.SelectionMode = SelectionMode.Single;
        _paneList.SelectionChanged += (_, e) => PaneSelected(e);
        _paneList.SelectedIndex = 0;

        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_paneList, 0);
        Grid.SetColumn(detail, 1);
        layout.Children.Add(_paneList);
        layout.Children.Add(detail);

        Content = layout;
    }

    private void AddPane(Grid detail, string title, params UIElement[] sections)
    {
        _paneList.Items.Add(new ListBoxItem { Content = title, Padding = new Thickness(12, 8, 12, 8) });

        var column = new StackPanel { Margin = new Thickness(28, 20, 28, 28) };
        column.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 28,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 20),
        });
        foreach (var section in sections)
        {
            column.Children.Add(section);
        }

        // 項目ごとに、スクロールの位置を持つ。
        var pane = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = column,
            Visibility = Visibility.Collapsed,
        };
        detail.Children.Add(pane);
        _panes.Add(pane);
    }

    private void PaneSelected(SelectionChangedEventArgs e)
    {
        // Ctrl を押しながら選んでいる項目を押すと、選択が外れる。どれかの項目を、いつも出しておく。
        if (_paneList.SelectedIndex < 0)
        {
            _paneList.SelectedItem = e.RemovedItems.Count > 0 ? e.RemovedItems[0] : _paneList.Items[0];
            return;
        }

        for (var index = 0; index < _panes.Count; index++)
        {
            _panes[index].Visibility = index == _paneList.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
