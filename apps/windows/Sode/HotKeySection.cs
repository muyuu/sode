using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 設定のウインドウの、ランチャーを出すホットキーの欄。
/// </summary>
/// <remarks>
/// アプリが終わるまで使い続けるウインドウに置く。
/// </remarks>
internal sealed class HotKeySection : StackPanel
{
    private readonly HotKeySetting _setting;
    private readonly HotKeyRecorder _recorder;

    private readonly Button _field = new();
    private readonly Button _reset = new();
    private readonly TextBlock _message = new();

    public HotKeySection(HotKeySetting setting)
    {
        _setting = setting;
        _recorder = new HotKeyRecorder(setting);

        Children.Add(new TextBlock
        {
            Text = "ランチャーを出すホットキー",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
        });
        var note = new TextBlock
        {
            Text =
                "欄を押してから、使いたいキーの組み合わせを押します。Ctrl、Alt、Win のどれかを含めます。"
                + "押しても欄に入らない組み合わせは、Windows か他のアプリが使っています。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        Children.Add(note);

        _field.MinWidth = 220;
        _field.Padding = new Thickness(12, 6, 12, 6);
        _field.Click += (_, _) => ToggleRecording();
        _field.PreviewKeyDown += (_, e) => KeyPressed(e);
        _field.PreviewKeyUp += (_, e) => KeyReleased(e);
        _field.LostKeyboardFocus += (_, _) => StopRecording();

        _reset.Content = "既定に戻す";
        _reset.Padding = new Thickness(12, 6, 12, 6);
        _reset.Margin = new Thickness(8, 0, 0, 0);
        _reset.Click += (_, _) =>
        {
            _recorder.Reset();
            Render();
        };

        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(_field);
        controls.Children.Add(_reset);
        Children.Add(controls);

        _message.TextWrapping = TextWrapping.Wrap;
        _message.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.CriticalText);
        _message.Margin = new Thickness(0, 8, 0, 0);
        Children.Add(_message);

        // 開くまでの間に、キーボードの配列が変わっていることがある。
        IsVisibleChanged += (_, _) =>
        {
            StopRecording();
            Render();
        };

        Render();
    }

    private void ToggleRecording()
    {
        if (_recorder.IsRecording)
        {
            _recorder.Stop();
        }
        else
        {
            _field.Focus();
            _recorder.Start();
        }

        Render();
    }

    private void StopRecording()
    {
        if (_recorder.IsRecording)
        {
            _recorder.Stop();
            Render();
        }
    }

    private void KeyPressed(KeyEventArgs e)
    {
        if (!_recorder.IsRecording)
        {
            return;
        }

        var key = KeyOf(e);
        // Tab での移動は残す。キーボードだけで、ほかの欄へ移れるようにする。
        if (key == Key.Tab && (Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.None)
        {
            return;
        }

        e.Handled = true;
        if (!e.IsRepeat)
        {
            _recorder.Press(Modifiers(), KeyInterop.VirtualKeyFromKey(key));
            Render();
        }
    }

    private void KeyReleased(KeyEventArgs e)
    {
        if (!_recorder.IsRecording)
        {
            return;
        }

        // 処理済みにしないと、Space を離したことが、欄を押したことになる。
        e.Handled = true;
        _recorder.Release(KeyInterop.VirtualKeyFromKey(KeyOf(e)));
        Render();
    }

    // Alt と一緒に押したキーと、入力メソッドが受けたキーは、本来のキーが別のプロパティに入る。
    private static Key KeyOf(KeyEventArgs e) => e.Key switch
    {
        Key.System => e.SystemKey,
        Key.ImeProcessed => e.ImeProcessedKey,
        Key.DeadCharProcessed => e.DeadCharProcessedKey,
        var key => key,
    };

    private static HotKeyModifiers Modifiers()
    {
        var pressed = Keyboard.Modifiers;
        var modifiers = HotKeyModifiers.None;

        if (pressed.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotKeyModifiers.Alt;
        }
        if (pressed.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotKeyModifiers.Control;
        }
        if (pressed.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotKeyModifiers.Shift;
        }
        if (pressed.HasFlag(ModifierKeys.Windows))
        {
            modifiers |= HotKeyModifiers.Windows;
        }

        return modifiers;
    }

    private void Render()
    {
        _field.Content = _recorder switch
        {
            { Pending: { } pending } => KeyboardLayout.Describe(pending),
            { IsRecording: true } => "キーを押す（Esc でやめる）",
            _ => KeyboardLayout.Describe(_setting.HotKey),
        };
        _reset.IsEnabled = _setting.HotKey != HotKey.Standard || !_setting.IsActive;

        _message.Text = Message();
        _message.Visibility = _message.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private string Message()
    {
        switch (_recorder.Problem)
        {
            case HotKeyProblem.NoKey:
                return "このキーは、ホットキーに使えません。";

            case HotKeyProblem.NoModifier:
                return "Ctrl、Alt、Win のどれかと一緒に押してください。";

            case HotKeyProblem.ShiftOnly:
                return "Shift だけでは、文字の入力と区別できません。Ctrl、Alt、Win のどれかも一緒に押してください。";

            case HotKeyProblem.NotRegistered:
                return "この組み合わせは、Windows か他のアプリが使っています。ホットキーは変わっていません。";

            case HotKeyProblem.NotSaved:
                return "設定を保存できませんでした。この変更は、sode を終了すると失われます。";
        }

        if (!_recorder.IsRecording && !_setting.IsActive)
        {
            return "今のホットキーは、Windows か他のアプリが使っているため、効いていません。ほかの組み合わせに変えてください。";
        }

        return "";
    }
}
