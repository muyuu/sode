using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Sode.Plugins;

/// <summary>
/// 設定のウインドウの、ランチャーから開くフォルダの欄。
/// </summary>
/// <remarks>
/// アプリが終わるまで使い続けるウインドウに置く。設定が変わったことを受け続ける。
/// </remarks>
internal sealed class OpenFolderSection : StackPanel
{
    // WPF の Fluent テーマの色の名前。OS のライトとダークに合わせて変わる。
    private const string QuietText = "TextFillColorSecondaryBrush";
    private const string CriticalText = "SystemFillColorCriticalBrush";

    private readonly OpenFolderSetting _setting;

    private readonly StackPanel _rows = new();
    private readonly TextBlock _empty = new();
    private readonly TextBlock _notSaved = new();

    public OpenFolderSection(OpenFolderSetting setting)
    {
        _setting = setting;

        Children.Add(new TextBlock
        {
            Text = "開くフォルダ",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
        });
        var note = new TextBlock
        {
            Text = "登録したフォルダは、ランチャーで名前を入れると、エクスプローラーで開けます。中のフォルダは並びません。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, QuietText);
        Children.Add(note);

        Children.Add(_rows);

        _empty.Text = "フォルダは登録されていません。「フォルダを追加…」を押して、開くフォルダを選びます。";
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

    private UIElement Row(string folder)
    {
        var path = new TextBlock
        {
            Text = folder,
            ToolTip = folder,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        problem.SetResourceReference(TextBlock.ForegroundProperty, CriticalText);
        ShowProblem(problem, folder);

        var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        description.Children.Add(path);
        description.Children.Add(problem);

        var remove = new Button
        {
            Content = "削除",
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        remove.Click += (_, _) => Report(_setting.Remove(folder));

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);
        row.Children.Add(description);

        return row;
    }

    // 遅いドライブでは確かめるのに時間がかかるので、UI のスレッドの外で確かめる。
    private static void ShowProblem(TextBlock message, string path)
    {
        Task.Run(() =>
        {
            if (FolderCheck.Problem(path) is not { } problem)
            {
                return;
            }

            // メッセージ ループが始まる前に呼ばれると、await の続きは UI のスレッドに戻らない。
            message.Dispatcher.InvokeAsync(() =>
            {
                message.Text = FolderOpener.MessageOf(problem);
                message.Visibility = Visibility.Visible;
            });
        });
    }

    private void AddFolder()
    {
        var dialog = new OpenFolderDialog { Title = "ランチャーから開くフォルダを選ぶ", Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            var saved = true;
            foreach (var folder in dialog.FolderNames)
            {
                saved &= _setting.Add(folder);
            }

            Report(saved);
        }
    }

    private void Report(bool saved)
    {
        _notSaved.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
    }
}
