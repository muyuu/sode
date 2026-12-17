using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Sode.Core;
using Sode.Kit;

namespace Sode;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var instance = SingleInstance.Acquire();
        if (instance is null)
        {
            return 0;
        }

        var path = HistoryPath;

        History history;
        try
        {
            history = History.Open(path);
        }
        catch (HistoryException error)
        {
            // 記録できないまま常駐すると、動いているように見えて何も残らない。
            // 保存先には手を加えず、理由を伝えて終わる。
            ShowCannotOpenHistory(path, error);
            return 1;
        }

        using (history)
        {
            Run(instance, history);
        }

        return 0;
    }

    private static string HistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sode", "history.db");

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sode", "settings.json");

    private static void Run(SingleInstance instance, History history)
    {
        // ウインドウを閉じても終わらない。終わるのは、メニューの「sode を終了」。
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        var clipboard = new SystemClipboard();

        var settings = new SettingsStore(SettingsPath);
        var appFolders = new AppFolderSetting(settings);

        // スタートメニューのアプリを先に並べる。同じものがフォルダにもあるときに、こちらが残る。
        var apps = new InstalledApps(() => StaThread.Run<IReadOnlyList<InstalledApp>>(() =>
        [
            .. ShellApps.Scan(),
            .. AppFolderScan.Apps(appFolders.Folders, ShellLink.TargetOf),
        ]));
        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        apps.Reload();

        // 探している途中で設定が変わると、その探索は前の設定で終わる。終わってから、もう一度探す。
        appFolders.Changed += () => apps.RefreshAsync().ContinueWith(_ => apps.Reload());

        var launcher = new Launcher(apps, history, clipboard);
        var window = new LauncherWindow(launcher, new AppIcons(), Finish);

        using var messages = new MessageWindow();
        messages.HotKeyPressed += window.Toggle;
        messages.ClipboardChanged += () => Record(clipboard, history);

        var hotKey = new HotKeySetting(settings, messages.RegisterHotKey);
        var settingsWindow = new SettingsWindow(hotKey, appFolders);

        using var tray = new TrayIcon(window.ShowLauncher, settingsWindow.ShowSettings, application.Shutdown)
        {
            HotKeyText = KeyboardLayout.Describe(hotKey.HotKey),
        };
        hotKey.Changed += () => tray.HotKeyText = KeyboardLayout.Describe(hotKey.HotKey);

        try
        {
            messages.ListenToClipboard();
        }
        catch (Win32Exception error)
        {
            Trace.TraceError($"クリップボードを監視できない: {error}");
            tray.Notify("クリップボードを監視できないため、コピーしたテキストが履歴に入りません。");
        }

        // 効かなくても、ランチャーは通知領域のアイコンから出せるので、常駐は続ける。
        if (!hotKey.Activate())
        {
            tray.Notify(
                $"{KeyboardLayout.Describe(hotKey.HotKey)} は、Windows か他のアプリが使っているため、ホットキーにできません。"
                + "通知領域のアイコンの「設定…」で、ほかの組み合わせに変えられます。");
        }

        instance.OnShowRequested(() => application.Dispatcher.InvokeAsync(window.ShowLauncher));

        application.Run();
    }

    private static void Record(SystemClipboard clipboard, History history)
    {
        if (ClipboardCapture.TextToRecord(clipboard) is not { } text)
        {
            return;
        }

        try
        {
            history.Add(text, DateTime.UtcNow);
        }
        catch (HistoryException error)
        {
            Trace.TraceError($"履歴に追加できない: {error}");
        }
    }

    private static void Finish(LauncherAction action, IntPtr previousWindow)
    {
        switch (action)
        {
            case LauncherAction.OpenApp open:
                Open(open.App);
                break;

            case LauncherAction.PasteClipboard:
                PasteInto(previousWindow);
                break;
        }
    }

    /// <summary>
    /// アプリを開く。開けないときは、理由を表示する。
    /// </summary>
    private static void Open(InstalledApp app)
    {
        try
        {
            ShellApps.Open(app);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            Trace.TraceError($"アプリを開けない: {error}");
            MessageBox.Show(
                error.Message, $"「{app.Name}」を開けませんでした", MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// クリップボードの内容を、<paramref name="window"/> に貼り付ける。
    /// </summary>
    private static void PasteInto(IntPtr window)
    {
        // ランチャーを閉じると、どのウインドウが前面になるかは Windows が決める。
        // 使っていたウインドウが残っていれば、それを前面に戻す。
        if (window != IntPtr.Zero && NativeMethods.IsWindow(window))
        {
            NativeMethods.SetForegroundWindow(window);
        }

        // キー入力の先が前面のウインドウに戻る前に送ると、貼り付けが届かない。
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            PasteKeystroke.Send();
        };
        timer.Start();
    }

    private static void ShowCannotOpenHistory(string path, HistoryException error)
    {
        var reason = error switch
        {
            HistoryException.StorageCorrupted corrupted =>
                $"ファイルの内容が壊れているか、この版の sode では扱えない形式です。\n{corrupted.message}",
            HistoryException.StorageUnavailable unavailable =>
                $"ファイルを開けないか、読めません。\n{unavailable.message}",
            _ => error.ToString(),
        };

        MessageBox.Show(
            $"{path}\n\n{reason}", "履歴を開けないため、sode を終了します", MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
