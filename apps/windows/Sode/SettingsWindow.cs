using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sode.Kit;
using Sode.Plugin;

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
    private readonly Dictionary<ListBoxItem, UIElement> _panes = [];

    /// <param name="plugins">始めてあるプラグイン。設定のあるものだけを、この順に並べる。</param>
    /// <param name="version">どの項目でも右下に出す、動いている sode の版。</param>
    public SettingsWindow(
        HotKeySetting hotKey, StartupSetting startup, IReadOnlyList<IPlugin> plugins, string version)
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

        var pluginViews = plugins
            .Select(plugin => (plugin.Title, View: plugin.MakeSettingsView()))
            .Where(plugin => plugin.View is not null)
            .ToList();
        if (pluginViews.Count > 0)
        {
            AddHeading("プラグイン");
        }
        foreach (var (title, view) in pluginViews)
        {
            AddPane(detail, title, view!);
        }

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
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var versionText = MakeVersionText(version);
        Grid.SetColumn(_paneList, 0);
        Grid.SetRowSpan(_paneList, 2);
        Grid.SetColumn(detail, 1);
        Grid.SetColumn(versionText, 1);
        Grid.SetRow(versionText, 1);
        layout.Children.Add(_paneList);
        layout.Children.Add(detail);
        layout.Children.Add(versionText);

        Content = layout;
    }

    /// <summary>
    /// 目立たない文字で出す版。不具合の報告に貼れるよう、選んでコピーできる。
    /// </summary>
    private static TextBox MakeVersionText(string version)
    {
        var text = new TextBox
        {
            Text = version,
            IsReadOnly = true,
            IsTabStop = false,
            FontSize = 12,
            MinHeight = 0,
            Padding = new Thickness(0),
            Margin = new Thickness(28, 6, 20, 10),
            HorizontalAlignment = HorizontalAlignment.Right,
            // テーマの入力欄の枠と下線を出さず、文字だけにする。PART_ContentHost は、TextBox が中身を置く決まりの名前。
            Template = new ControlTemplate(typeof(TextBox))
            {
                VisualTree = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"),
            },
        };
        text.SetResourceReference(ForegroundProperty, ThemeBrush.QuietText);

        return text;
    }

    private void AddHeading(string title) => _paneList.Items.Add(new ListBoxItem
    {
        Content = title,
        FontSize = 12,
        Padding = new Thickness(12, 16, 12, 4),
        // 選べず、上下のキーでも飛ばされる。
        IsEnabled = false,
    });

    private void AddPane(Grid detail, string title, params UIElement[] sections)
    {
        var item = new ListBoxItem { Content = title, Padding = new Thickness(12, 8, 12, 8) };
        _paneList.Items.Add(item);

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
        _panes.Add(item, pane);
    }

    private void PaneSelected(SelectionChangedEventArgs e)
    {
        // Ctrl を押しながら選んでいる項目を押すと、選択が外れる。どれかの項目を、いつも出しておく。
        if (_paneList.SelectedIndex < 0)
        {
            _paneList.SelectedItem = e.RemovedItems.Count > 0 ? e.RemovedItems[0] : _paneList.Items[0];
            return;
        }

        foreach (var (item, pane) in _panes)
        {
            pane.Visibility = item == _paneList.SelectedItem ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
