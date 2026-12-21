using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sode.Core;

namespace Sode;

/// <summary>
/// スニペットを管理するウインドウ。入力を <see cref="SnippetManager"/> に渡し、その状態を描く。
/// </summary>
/// <remarks>
/// 渡す <see cref="SnippetManager"/> は、このウインドウを使う間、捨てずにおく。
/// </remarks>
internal sealed class SnippetManagerWindow : ResidentWindow
{
    /// <summary>
    /// 一覧の行。<paramref name="Id"/> が <c>null</c> のものは、まだ保存していない、追加するスニペット。
    /// </summary>
    private sealed record Row(ulong? Id, string Name);

    private readonly SnippetManager _manager;

    private readonly ListBox _list = new();
    private readonly Button _remove = new();
    private readonly DockPanel _editor = new();
    private readonly TextBox _name = new();
    private readonly TextBox _body = new();
    private readonly TextBlock _message = new();
    private readonly Button _revert = new();
    private readonly Button _save = new();
    private readonly TextBlock _empty = new();

    private SnippetEditing? _shownEditing;
    private bool _rendering;

    public SnippetManagerWindow(SnippetManager manager)
    {
        _manager = manager;

        Title = "スニペット";
        Width = 760;
        Height = 500;
        MinWidth = 560;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontSize = 14;

        SetUpEditor();

        _empty.Text = "スニペットはまだありません\n左下の ＋ を押すと、追加できます";
        _empty.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        _empty.TextAlignment = TextAlignment.Center;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;

        var detail = new Grid { Margin = new Thickness(16) };
        detail.Children.Add(_editor);
        detail.Children.Add(_empty);

        var sidebar = Sidebar();
        sidebar.Width = 220;

        var root = new DockPanel();
        DockPanel.SetDock(sidebar, Dock.Left);
        root.Children.Add(sidebar);
        root.Children.Add(detail);
        Content = root;

        PreviewKeyDown += (_, e) => KeyPressed(e);

        Render();
    }

    /// <summary>
    /// 未保存の変更を保存する。保存できたら <c>true</c>。保存できなければ、理由を表示する。
    /// </summary>
    public bool FinishEditing()
    {
        var finished = _manager.FinishEditing();
        Render();

        return finished;
    }

    protected override bool PrepareToClose() => FinishEditing();

    private FrameworkElement Sidebar()
    {
        _list.BorderThickness = new Thickness(0, 0, 0, 1);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_list, "スニペット");
        _list.SelectionChanged += (_, _) => RowSelected();

        var add = new Button();
        SetUpListButton(add, "＋", "スニペットを追加");
        add.Click += (_, _) => Add();

        SetUpListButton(_remove, "－", "選んだスニペットを削除");
        _remove.Click += (_, _) => Remove();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
        buttons.Children.Add(add);
        buttons.Children.Add(_remove);

        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(_list);

        var sidebar = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = panel,
        };
        sidebar.SetResourceReference(Border.BorderBrushProperty, ThemeBrush.Divider);

        return sidebar;
    }

    private static void SetUpListButton(Button button, string symbol, string description)
    {
        button.Content = symbol;
        button.ToolTip = description;
        button.Width = 32;
        button.Height = 28;
        button.Margin = new Thickness(0, 0, 4, 0);
        AutomationProperties.SetName(button, description);
    }

    private void SetUpEditor()
    {
        _name.Padding = new Thickness(4);
        AutomationProperties.SetName(_name, "名前");
        _name.TextChanged += (_, _) => InputChanged(() => _manager.SetName(_name.Text));

        // 本文は、書いたとおりに貼り付けられるもの。字下げや桁が見えるよう、等幅にする。
        _body.FontFamily = new FontFamily("Consolas, MS Gothic");
        _body.Padding = new Thickness(4);
        _body.AcceptsReturn = true;
        _body.AcceptsTab = true;
        _body.TextWrapping = TextWrapping.Wrap;
        _body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        AutomationProperties.SetName(_body, "本文");
        _body.TextChanged += (_, _) => InputChanged(() => _manager.SetBody(_body.Text));

        _message.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.CriticalText);
        _message.TextWrapping = TextWrapping.Wrap;
        _message.VerticalAlignment = VerticalAlignment.Center;

        _revert.Content = "変更を取り消す";
        _revert.Padding = new Thickness(12, 4, 12, 4);
        _revert.Margin = new Thickness(12, 0, 8, 0);
        _revert.VerticalAlignment = VerticalAlignment.Center;
        _revert.Click += (_, _) =>
        {
            _manager.Revert();
            Render();
        };

        _save.Content = "保存";
        _save.ToolTip = "保存（Ctrl+S）";
        _save.Padding = new Thickness(20, 4, 20, 4);
        _save.VerticalAlignment = VerticalAlignment.Center;
        _save.Click += (_, _) => Save();

        // メッセージが 1 行か 2 行出ても、本文の欄の高さを変えない。
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0), MinHeight = 40 };
        DockPanel.SetDock(_save, Dock.Right);
        DockPanel.SetDock(_revert, Dock.Right);
        footer.Children.Add(_save);
        footer.Children.Add(_revert);
        footer.Children.Add(_message);

        var nameLabel = new TextBlock { Text = "名前", Margin = new Thickness(0, 0, 0, 4) };
        var bodyLabel = new TextBlock { Text = "本文", Margin = new Thickness(0, 12, 0, 4) };

        foreach (var element in new FrameworkElement[] { nameLabel, _name, bodyLabel })
        {
            DockPanel.SetDock(element, Dock.Top);
            _editor.Children.Add(element);
        }
        DockPanel.SetDock(footer, Dock.Bottom);
        _editor.Children.Add(footer);
        _editor.Children.Add(_body);
    }

    private void KeyPressed(KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (CanSave(_manager.State()))
            {
                Save();
            }
            e.Handled = true;
        }
    }

    private void InputChanged(Action apply)
    {
        if (_rendering)
        {
            return;
        }

        apply();
        RenderControls(_manager.State());
    }

    private void RowSelected()
    {
        if (_rendering)
        {
            return;
        }

        var moved = (_list.SelectedItem as ListBoxItem)?.Tag is not Row { Id: { } id } || _manager.Select(id);

        // 移れなかったときは、選択を元の行に戻す。
        Render();
        if (!moved)
        {
            FocusProblem();
        }
    }

    private void Add()
    {
        var started = _manager.StartNew();
        Render();

        if (started)
        {
            _name.Focus();
        }
        else
        {
            FocusProblem();
        }
    }

    private void Remove()
    {
        _manager.RequestDeletion();
        Render();

        if (_manager.State().DeletionCandidate is not { } candidate)
        {
            return;
        }

        var answer = MessageBox.Show(
            this, $"「{candidate.Name}」を削除しますか？\n\n削除したスニペットは、元に戻せません。", "スニペットを削除",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK)
        {
            _manager.ConfirmDeletion();
        }
        else
        {
            _manager.CancelDeletion();
        }
        Render();
    }

    private void Save()
    {
        var saved = _manager.Save();
        Render();

        if (!saved)
        {
            FocusProblem();
        }
    }

    /// <summary>
    /// 保存できない理由が入力にあるときに、直す欄へ移る。
    /// </summary>
    private void FocusProblem()
    {
        switch (_manager.State().Problem)
        {
            case SnippetProblem.EmptyName:
                _name.Focus();
                break;

            case SnippetProblem.EmptyBody:
                _body.Focus();
                break;
        }
    }

    private void Render()
    {
        // ここで選択と入力欄を書き換えたことを、操作として扱わない。
        _rendering = true;
        try
        {
            var state = _manager.State();

            RenderList(state);

            // 同じ内容を入れ直すと、入力の位置が失われる。
            if (_name.Text != state.Name)
            {
                _name.Text = state.Name;
            }
            if (_body.Text != state.Body)
            {
                _body.Text = state.Body;
            }

            if (_shownEditing != state.Editing)
            {
                _shownEditing = state.Editing;
                ClearUndo(_name);
                ClearUndo(_body);
            }

            _editor.Visibility = state.Editing is null ? Visibility.Collapsed : Visibility.Visible;
            _empty.Visibility = state.Editing is null ? Visibility.Visible : Visibility.Collapsed;

            RenderControls(state);
        }
        finally
        {
            _rendering = false;
        }
    }

    private void RenderList(SnippetManagerState state)
    {
        List<Row> rows = [.. state.Snippets.Select(snippet => new Row(snippet.Id, snippet.Name))];
        if (state.Editing is SnippetEditing.New)
        {
            rows.Add(new Row(null, "新しいスニペット"));
        }

        // 変わらない行を作り直すと、キーボードのフォーカスが一覧から外れて、上下キーで続けて動かせなくなる。
        // 名前が変わらない行どうしの順は変わらないので、残りを正しい位置に足せば、並びが合う。
        foreach (var item in _list.Items.Cast<ListBoxItem>().ToList())
        {
            if (item.Tag is not Row row || !rows.Contains(row))
            {
                _list.Items.Remove(item);
            }
        }
        for (var i = 0; i < rows.Count; i++)
        {
            if (i == _list.Items.Count || !rows[i].Equals(((ListBoxItem)_list.Items[i]).Tag))
            {
                _list.Items.Insert(i, ItemFor(rows[i]));
            }
        }

        var editedId = (state.Editing as SnippetEditing.Existing)?.Id;
        _list.SelectedIndex = state.Editing is null ? -1 : rows.FindIndex(row => row.Id == editedId);
        if (_list.SelectedItem is { } selected)
        {
            _list.ScrollIntoView(selected);
        }
    }

    private static ListBoxItem ItemFor(Row row) => new()
    {
        Tag = row,
        Padding = new Thickness(8, 4, 8, 4),
        Content = new TextBlock
        {
            Text = row.Name,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontStyle = row.Id is null ? FontStyles.Italic : FontStyles.Normal,
        },
    };

    private static bool CanSave(SnippetManagerState state) =>
        state.HasUnsavedChanges || state.Editing is SnippetEditing.New;

    private void RenderControls(SnippetManagerState state)
    {
        _save.IsEnabled = CanSave(state);
        _revert.IsEnabled = CanSave(state);
        _remove.IsEnabled = state.Editing is not null;

        _message.Text = state.Problem switch
        {
            SnippetProblem.EmptyName => "名前を入れてください。",
            SnippetProblem.EmptyBody => "本文を入れてください。",
            SnippetProblem.Storage storage => $"スニペットの保存先に書き込めませんでした。{storage.Message}",
            _ => "",
        };
    }

    // 残っていると、Ctrl+Z で、前に選んでいたスニペットの内容が入る。
    private static void ClearUndo(TextBox box)
    {
        box.IsUndoEnabled = false;
        box.IsUndoEnabled = true;
    }
}
