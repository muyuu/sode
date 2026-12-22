using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Sode.Core;
using Sode.Kit;

namespace Sode;

/// <summary>
/// ランチャーのウインドウ。入力を <see cref="Launcher"/> に渡し、その状態を描く。
/// </summary>
internal sealed class LauncherWindow : Window
{
    private readonly Launcher _launcher;
    private readonly PluginRegistry _plugins;
    private readonly IClipboard _clipboard;
    private readonly Action<LauncherAction, IntPtr> _onFinish;

    private readonly TextBlock _modeTitle = new();
    private readonly Border _modeBadge;
    private readonly TextBox _input = new();
    private readonly TextBlock _placeholder = new();
    private readonly LauncherRowList _list;
    private readonly TextBlock _empty = new();
    private readonly TextBlock _notice = new();

    private IntPtr _handle;
    private IntPtr _previousWindow;
    private bool _rendering;

    /// <summary>ランチャーを出したときの、日本語入力などのオンとオフ。出していないときは <c>null</c>。</summary>
    private InputMethodState? _previousImeState;

    /// <param name="plugins">出すたびに、出す直前だと伝える。</param>
    /// <param name="clipboard">確定したものの内容を書く。</param>
    /// <param name="onFinish">
    /// 確定したものに、ウインドウを閉じた後に行うことがあるときに、閉じてから呼ばれる。
    /// 2 つ目の引数は、ランチャーを出す前に使われていたウインドウ。無いときは 0。
    /// </param>
    public LauncherWindow(
        Launcher launcher, PluginRegistry plugins, IClipboard clipboard, AppIcons icons,
        ImageThumbnails<ImageSource> thumbnails, Action<LauncherAction, IntPtr> onFinish)
    {
        _launcher = launcher;
        _plugins = plugins;
        _clipboard = clipboard;
        _onFinish = onFinish;
        _list = new LauncherRowList(icons, thumbnails);

        Title = "sode";
        Width = 600;
        Height = 400;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Topmost = true;
        SetResourceReference(BackgroundProperty, ThemeBrush.Background);
        SetResourceReference(BorderBrushProperty, ThemeBrush.Border);
        BorderThickness = new Thickness(1);
        FontSize = 14;

        _modeBadge = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _modeTitle,
        };
        _modeBadge.SetResourceReference(Border.BackgroundProperty, ThemeBrush.Accent);
        _modeTitle.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.TextOnAccent);

        _input.FontSize = 20;
        _input.BorderThickness = new Thickness(0);
        _input.Background = Brushes.Transparent;
        _input.Padding = new Thickness(10, 12, 10, 12);
        _input.VerticalContentAlignment = VerticalAlignment.Center;
        _input.TextChanged += (_, _) => InputChanged();

        _placeholder.FontSize = 20;
        _placeholder.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.PlaceholderText);
        _placeholder.IsHitTestVisible = false;
        _placeholder.Margin = new Thickness(14, 0, 0, 0);
        _placeholder.VerticalAlignment = VerticalAlignment.Center;

        var inputArea = new Grid();
        inputArea.Children.Add(_placeholder);
        inputArea.Children.Add(_input);

        var header = new DockPanel();
        DockPanel.SetDock(_modeBadge, Dock.Left);
        header.Children.Add(_modeBadge);
        header.Children.Add(inputArea);

        var separator = new Border { Height = 1 };
        separator.SetResourceReference(Border.BackgroundProperty, ThemeBrush.Divider);

        _empty.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        _empty.TextAlignment = TextAlignment.Center;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;

        _notice.TextWrapping = TextWrapping.Wrap;
        _notice.Margin = new Thickness(14, 8, 14, 10);
        _notice.Visibility = Visibility.Collapsed;

        var body = new Grid();
        body.Children.Add(_list);
        body.Children.Add(_empty);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(separator, Dock.Top);
        DockPanel.SetDock(_notice, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(separator);
        root.Children.Add(_notice);
        root.Children.Add(body);
        Content = root;

        PreviewKeyDown += (_, e) => KeyPressed(e);
        _list.PreviewMouseLeftButtonUp += (_, e) => RowClicked(e);
        Deactivated += (_, _) => HideLauncher();
    }

    /// <summary>
    /// Ctrl+, が押されたときに、ウインドウを閉じてから起きる。
    /// </summary>
    public event Action? SettingsRequested;

    /// <summary>
    /// 閉じていれば出し、出ていれば何もせずに閉じる。
    /// </summary>
    public void Toggle()
    {
        if (IsVisible)
        {
            HideLauncher();
        }
        else
        {
            ShowLauncher();
        }
    }

    /// <summary>
    /// 最初の状態にして、ポインターのあるディスプレイに出す。出ているときは、最初の状態に戻すだけ。
    /// </summary>
    public void ShowLauncher()
    {
        if (!IsVisible)
        {
            _previousWindow = NativeMethods.GetForegroundWindow();
        }

        _plugins.LauncherWillOpen();
        _launcher.Open();
        Render(rowsChanged: true);

        if (_handle == IntPtr.Zero)
        {
            _handle = new WindowInteropHelper(this).EnsureHandle();
        }

        MoveToScreenWithPointer();
        Show();

        // 倍率の違うディスプレイへ移ると、出した後にウインドウの大きさが変わることがある。
        MoveToScreenWithPointer();

        Activate();
        _input.Focus();

        // 前回の入力が残っているときは、打つと全体が置き換わるようにする。
        _input.SelectAll();

        _previousImeState ??= InputMethod.Current.ImeState;
        InputMethod.Current.ImeState = InputMethodState.Off;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 で閉じると、ウインドウが破棄されて出し直せなくなる。
        e.Cancel = true;
        HideLauncher();

        base.OnClosing(e);
    }

    private void HideLauncher()
    {
        if (IsVisible)
        {
            // 日本語入力のオンとオフは、Windows の設定によって、ほかのアプリと共有される。
            if (_previousImeState is { } imeState)
            {
                _previousImeState = null;
                InputMethod.Current.ImeState = imeState;
            }

            Hide();
        }
    }

    private void InputChanged()
    {
        if (_rendering)
        {
            return;
        }

        _launcher.SetQuery(_input.Text);
        Render(rowsChanged: true);
    }

    // 変換中の Enter や上下、Backspace は、入力メソッドが受けて、ここには別のキー（ImeProcessed）として来る。
    private void KeyPressed(KeyEventArgs e)
    {
        var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            HideLauncher();
            SettingsRequested?.Invoke();
            e.Handled = true;
            return;
        }

        if (LauncherRowKey.RowIndex(e.Key, Keyboard.Modifiers, e.IsRepeat) is { } index)
        {
            ConfirmRow(index);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                _launcher.SelectNext();
                Render();
                break;

            case Key.Up:
                _launcher.SelectPrevious();
                Render();
                break;

            case Key.Enter:
                Confirm();
                break;

            case Key.Escape:
                HideLauncher();
                break;

            case Key.Back when _input.Text.Length == 0 && _launcher.LeaveMode():
                Render(rowsChanged: true);
                break;

            default:
                return;
        }

        e.Handled = true;
    }

    private void RowClicked(MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;
        while (element is not null and not ListBoxItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        if (element is not ListBoxItem container)
        {
            return;
        }

        var index = _list.ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0)
        {
            return;
        }

        ConfirmRow(index);
        e.Handled = true;
    }

    /// <summary>
    /// <paramref name="index"/> の位置の行を選んで確定する。行が無いときは何もしない。
    /// </summary>
    private void ConfirmRow(int index)
    {
        if (index >= _list.Items.Count)
        {
            return;
        }

        _launcher.Select((uint)index);
        Confirm();
    }

    private void Confirm()
    {
        switch (_launcher.Confirm(_clipboard))
        {
            case LauncherOutcome.EnteredMode:
                Render(rowsChanged: true);
                break;

            case LauncherOutcome.Finished finished:
                var previousWindow = _previousWindow;
                HideLauncher();
                if (finished.Action is { } action)
                {
                    _onFinish(action, previousWindow);
                }
                break;

            default:
                Render();
                break;
        }
    }

    /// <param name="rowsChanged">
    /// 最後に描いてから、行が変わったかもしれない。行は、入力・モード・出し直しでだけ変わる。
    /// <c>false</c> のときは、一覧を作り直さない。
    /// </param>
    private void Render(bool rowsChanged = false)
    {
        var state = _launcher.State();

        // ここで入力欄を書き換えたことを、入力として扱わない。
        _rendering = true;
        try
        {
            if (_input.Text != state.Query)
            {
                _input.Text = state.Query;
            }

            var title = LauncherRowList.TitleOf(state.Mode);
            _modeTitle.Text = title;
            _modeBadge.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            _placeholder.Text = state.Mode switch
            {
                LauncherMode.Root => "アプリの名前、キーワード、または式",
                LauncherMode.History => "履歴を検索（空のときに Backspace で戻る）",
                LauncherMode.Snippets => "スニペットを検索（空のときに Backspace で戻る）",
                _ => "",
            };
            _placeholder.Visibility =
                _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (rowsChanged)
            {
                _list.Expression = state.Query;
                _list.ItemsSource = state.Rows;
            }
            _list.SelectedIndex = state.SelectedIndex is { } index ? (int)index : -1;

            ShowNotice(state.ConfirmationFailure is { } failure ? $"⚠ {MessageOf(failure)}" : "");
            if (_list.SelectedItem is { } selected)
            {
                _list.ScrollIntoView(selected);
            }

            _empty.Text = (state.Mode, state.EmptyReason) switch
            {
                (_, null) => "",
                (LauncherMode.Root, _) => "一致するアプリはありません",
                (LauncherMode.History, LauncherEmptyReason.NoItems) =>
                    "履歴はまだありません\nコピーすると、ここに並びます",
                (LauncherMode.History, _) => "一致する項目はありません",
                (LauncherMode.Snippets, LauncherEmptyReason.Unavailable) =>
                    "スニペットを開けませんでした\n通知領域のアイコンの「スニペット…」を選ぶと、理由が出ます",
                (LauncherMode.Snippets, _) => "一致するスニペットはありません",
                _ => "",
            };
        }
        finally
        {
            _rendering = false;
        }
    }

    /// <summary>
    /// 一覧の下に <paramref name="message"/> を出す。空のときは、出ているものを消す。
    /// </summary>
    private void ShowNotice(string message)
    {
        if (_notice.Text == message)
        {
            return;
        }

        _notice.Text = message;
        _notice.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        // 一覧の高さが決まってからでないと、選んだ行を見える位置まで動かせない。
        UpdateLayout();
    }

    private static string MessageOf(LauncherConfirmationFailure failure)
    {
        switch (failure)
        {
            case LauncherConfirmationFailure.ImageUnreadable:
                return "画像を読めないため、貼り付けられません";

            case LauncherConfirmationFailure.FilesNotFound { Missing: var missing, Total: var total }:
                var name = $"「{FilesSummary.Of([missing[0]]).Line}」";
                if (total == 1)
                {
                    return $"{name}が見つからないため、貼り付けられません";
                }

                var names = missing.Length == 1 ? name : $"{name}など";
                return $"{total} 件のうち {missing.Length} 件（{names}）が見つからないため、貼り付けられません";

            default:
                throw new ArgumentOutOfRangeException(nameof(failure));
        }
    }

    /// <summary>
    /// ポインターのあるディスプレイの、左右の中央、上から 35% の位置へ動かす。
    /// </summary>
    private void MoveToScreenWithPointer()
    {
        if (!NativeMethods.GetCursorPos(out var pointer))
        {
            return;
        }

        var monitor = NativeMethods.MonitorFromPoint(pointer, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO
        {
            Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>(),
        };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return;
        }
        var area = info.Work;

        // 位置は物理ピクセルで決める。WPF の座標は倍率を掛ける前の値で、ディスプレイごとに倍率が違うと合わない。
        // 先にそのディスプレイへ入れて、ウインドウの大きさをそこの倍率に合わせさせる。
        Move(area.Left, area.Top);

        if (!NativeMethods.GetWindowRect(_handle, out var frame))
        {
            return;
        }

        Move(
            area.Left + (area.Width - frame.Width) / 2,
            area.Top + (int)((area.Height - frame.Height) * 0.35));
    }

    private void Move(int x, int y)
    {
        NativeMethods.SetWindowPos(
            _handle, IntPtr.Zero, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }
}
