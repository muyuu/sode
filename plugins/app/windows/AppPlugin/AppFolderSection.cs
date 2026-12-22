using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Sode.Plugins;

/// <summary>
/// 設定のウインドウの、アプリを探すフォルダの欄。
/// </summary>
/// <remarks>
/// アプリが終わるまで使い続けるウインドウに置く。設定が変わったことを受け続ける。
/// </remarks>
internal sealed class AppFolderSection : StackPanel
{
    // WPF の Fluent テーマの色の名前。OS のライトとダークに合わせて変わる。
    private const string QuietText = "TextFillColorSecondaryBrush";
    private const string CriticalText = "SystemFillColorCriticalBrush";

    private readonly AppFolderSetting _setting;

    private readonly StackPanel _rows = new();
    private readonly TextBlock _empty = new();
    private readonly TextBlock _notSaved = new();

    public AppFolderSection(AppFolderSetting setting)
    {
        _setting = setting;

        Children.Add(new TextBlock
        {
            Text = "アプリを探すフォルダ",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
        });
        var note = new TextBlock
        {
            Text =
                "登録したフォルダにある実行ファイル（.exe）とショートカット（.lnk）が、ランチャーにアプリとして並びます。"
                + $"「下の階層も探す」を選ぶと、{AppFolderScan.MaxDepth} 階層下までのフォルダも探します。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, QuietText);
        Children.Add(note);

        Children.Add(_rows);

        _empty.Text = "フォルダは登録されていません。「フォルダを追加…」を押して、アプリを探すフォルダを選びます。";
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.Margin = new Thickness(0, 0, 0, 12);
        Children.Add(_empty);

        var add = new Button
        {
            Content = "フォルダを追加…",
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        add.Click += (_, _) => AddFolder();
        Children.Add(add);

        _notSaved.Text = "設定を保存できませんでした。この変更は、sode を終了すると失われます。";
        _notSaved.TextWrapping = TextWrapping.Wrap;
        _notSaved.SetResourceReference(TextBlock.ForegroundProperty, CriticalText);
        _notSaved.Margin = new Thickness(0, 12, 0, 0);
        _notSaved.Visibility = Visibility.Collapsed;
        Children.Add(_notSaved);

        _setting.Changed += Render;
        // 開いている間に、フォルダが消えたり、ドライブがつながったりする。
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Render();
            }
        };

        Render();
    }

    private void Render()
    {
        _rows.Children.Clear();
        foreach (var folder in _setting.Folders)
        {
            _rows.Children.Add(Row(folder));
        }

        _empty.Visibility = _setting.Folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement Row(AppFolder folder)
    {
        var path = new TextBlock
        {
            Text = folder.Path,
            ToolTip = folder.Path,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var unreadable = new TextBlock
        {
            Text = "このフォルダは、無いか、読めません。ランチャーには並びません。",
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        unreadable.SetResourceReference(TextBlock.ForegroundProperty, CriticalText);
        ShowWhenUnreadable(unreadable, folder.Path);

        var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        description.Children.Add(path);
        description.Children.Add(unreadable);

        var includesSubfolders = new CheckBox
        {
            Content = "下の階層も探す",
            IsChecked = folder.IncludesSubfolders,
            Margin = new Thickness(12, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        includesSubfolders.Click += (_, _) => Report(
            _setting.SetIncludesSubfolders(folder.Path, includesSubfolders.IsChecked == true));

        var remove = new Button
        {
            Content = "削除",
            Padding = new Thickness(12, 4, 12, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        remove.Click += (_, _) => Report(_setting.Remove(folder.Path));

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(includesSubfolders, Dock.Right);
        row.Children.Add(remove);
        row.Children.Add(includesSubfolders);
        row.Children.Add(description);

        return row;
    }

    // 遅いドライブでは確かめるのに時間がかかるので、UI のスレッドの外で確かめる。
    private static void ShowWhenUnreadable(TextBlock message, string path)
    {
        Task.Run(() =>
        {
            if (AppFolderScan.CanRead(path))
            {
                return;
            }

            // メッセージ ループが始まる前に呼ばれると、await の続きは UI のスレッドに戻らない。
            message.Dispatcher.InvokeAsync(() => message.Visibility = Visibility.Visible);
        });
    }

    private void AddFolder()
    {
        var dialog = new OpenFolderDialog { Title = "アプリを探すフォルダを選ぶ" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            Report(_setting.Add(dialog.FolderName));
        }
    }

    private void Report(bool saved)
    {
        _notSaved.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
    }
}
