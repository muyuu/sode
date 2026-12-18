using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Sode.Kit;

namespace Sode;

/// <summary>
/// 設定のウインドウの、サインイン時に起動するかの欄。
/// </summary>
internal sealed class StartupSection : StackPanel
{
    private readonly StartupSetting _setting;

    private readonly CheckBox _enabled = new();
    private readonly StackPanel _disabledInWindows = new();
    private readonly TextBlock _problem = new();

    public StartupSection(StartupSetting setting)
    {
        _setting = setting;

        Children.Add(new TextBlock
        {
            Text = "起動",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8),
        });

        _enabled.Content = "サインイン時に起動する";
        _enabled.Click += (_, _) => Change(_enabled.IsChecked == true);
        Children.Add(_enabled);

        _disabledInWindows.Margin = new Thickness(0, 8, 0, 0);
        var disabledNote = new TextBlock
        {
            Text =
                "Windows の「スタートアップ アプリ」で無効になっているため、起動しません。"
                + "タスク マネージャーか Windows の設定の「スタートアップ アプリ」で、sode を有効にしてください。",
            TextWrapping = TextWrapping.Wrap,
        };
        disabledNote.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.CriticalText);
        _disabledInWindows.Children.Add(disabledNote);
        var openWindowsSettings = new Button
        {
            Content = "Windows の設定を開く",
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        openWindowsSettings.Click += (_, _) => OpenWindowsSettings();
        _disabledInWindows.Children.Add(openWindowsSettings);
        Children.Add(_disabledInWindows);

        _problem.TextWrapping = TextWrapping.Wrap;
        _problem.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.CriticalText);
        _problem.Margin = new Thickness(0, 8, 0, 0);
        Children.Add(_problem);

        Refresh();
    }

    /// <summary>
    /// Windows の側で変えられた状態を、表示に反映する。
    /// </summary>
    public void Refresh()
    {
        Render(null);
    }

    private void Change(bool enabled)
    {
        Render(_setting.SetEnabled(enabled));
    }

    private void Render(StartupProblem? problem)
    {
        var state = _setting.State;

        _enabled.IsChecked = state == StartupState.On;
        // 使う人が Windows で無効にしたものは、Windows でしか有効に戻せない。
        _enabled.IsEnabled = state != StartupState.DisabledInWindows;
        _disabledInWindows.Visibility =
            state == StartupState.DisabledInWindows ? Visibility.Visible : Visibility.Collapsed;

        _problem.Text = problem switch
        {
            null => "",
            StartupProblem.PathTooLong =>
                "sode の実行ファイルのパスが長すぎて、登録できません。もっと浅いフォルダに移してから起動し直してください。",
            StartupProblem.Failed failed => $"変更できませんでした。{failed.Message}",
            _ => throw new ArgumentOutOfRangeException(nameof(problem)),
        };
        _problem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OpenWindowsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception error)
        {
            Trace.TraceError($"Windows の設定を開けない: {error}");
        }
    }
}
