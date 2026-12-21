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
    private static int Main(string[] args)
    {
        // サインイン時の起動は、使う人がランチャーを出そうとしたものではない。
        using var instance = SingleInstance.Acquire(asksToShow: !args.Contains(StartupSetting.LaunchArgument));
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

    private static string HistoryPath => PathInDataFolder("history.db");

    private static string SnippetsPath => PathInDataFolder("snippets.db");

    private static string AppUsagePath => PathInDataFolder("usage.db");

    private static string SettingsPath => PathInDataFolder("settings.json");

    private static string PathInDataFolder(string name) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sode", name);

    private static void Run(SingleInstance instance, History history)
    {
        // ウインドウを閉じても終わらない。終わるのは、メニューの「sode を終了」。
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // ライトとダーク、アクセントカラーを OS に合わせ、設定を変えたときにも追いつかせる。
#pragma warning disable WPF0001 // .NET では試験的な API とされている。
        application.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001

        var clipboard = new SystemClipboard();

        var settings = new SettingsStore(SettingsPath);
        var appFolders = new AppFolderSetting(settings);
        var openFolders = new OpenFolderSetting(settings, KnownFolders.Everyday());

        // スタートメニューのアプリを先に並べる。同じものがフォルダにもあるときに、こちらが残る。
        var apps = new InstalledApps(() => StaThread.Run<IReadOnlyList<InstalledApp>>(() =>
        [
            .. ShellApps.Scan(),
            .. AppFolderScan.Apps(appFolders.Folders, ShellLink.TargetOf),
        ]));

        // 探している途中で設定が変わると、その探索は前の設定で終わる。終わってから、もう一度探す。
        appFolders.Changed += () => apps.RefreshAsync().ContinueWith(_ => apps.Reload());

        // スニペットを開けなくても、履歴は使える。開けない理由は、スニペットを使おうとしたときに伝える。
        SnippetException? snippetsFailure = null;
        Snippets? openedSnippets = null;
        try
        {
            openedSnippets = Snippets.Open(SnippetsPath);
        }
        catch (SnippetException error)
        {
            Trace.TraceError($"スニペットを開けない: {error}");
            snippetsFailure = error;
        }
        using var snippets = openedSnippets;
        using var snippetManager = snippets is null ? null : new SnippetManager(snippets);
        var snippetsWindow = snippetManager is null ? null : new SnippetManagerWindow(snippetManager);

        void ShowSnippets()
        {
            if (snippetsWindow is not null)
            {
                snippetsWindow.ShowInFront();
            }
            else if (snippetsFailure is not null)
            {
                ShowCannotOpenSnippets(SnippetsPath, snippetsFailure);
            }
        }

        using var appUsage = OpenAppUsage();

        using var thumbnailWorker = new SerialWorker("sode thumbnails");

        using var launcher = new Launcher(history, snippets, appUsage);
        apps.Changed += () => launcher.SetApplications([.. apps.Apps.Select(app => app.ToLauncherApplication())]);
        openFolders.Changed += () => launcher.SetFolders(FolderNames.ToLauncherFolders(openFolders.Folders));
        launcher.SetFolders(FolderNames.ToLauncherFolders(openFolders.Folders));
        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        apps.Reload();

        var window = new LauncherWindow(
            launcher, apps, clipboard, new AppIcons(), HistoryThumbnails.Create(history, thumbnailWorker),
            (action, previousWindow) => Finish(action, previousWindow, ShowSnippets));

        // 終わるときは、変換を待っているコピーを入れ終えてから、履歴を閉じる。
        using var recorder = new HistoryRecorder(history, ImageConversion.ToPng);

        using var messages = new MessageWindow();
        messages.HotKeyPressed += window.Toggle;
        messages.ClipboardChanged += () =>
        {
            if (ClipboardCapture.ContentToRecord(clipboard) is { } content)
            {
                recorder.Record(content, DateTime.UtcNow);
            }
        };

        var hotKey = new HotKeySetting(settings, messages.RegisterHotKey);

        var startup = new StartupSetting(new StartupRegistration(), Environment.ProcessPath ?? "");
        if (startup.Repair() is { } problem)
        {
            Trace.TraceError($"サインイン時の起動の登録を、今の場所に直せない: {problem}");
        }

        var settingsWindow = new SettingsWindow(hotKey, appFolders, openFolders, startup);
        window.SettingsRequested += settingsWindow.ShowInFront;

        void Quit()
        {
            // 保存できない書きかけのスニペットを、黙って捨てない。
            if (snippetsWindow is not null && !snippetsWindow.FinishEditing())
            {
                snippetsWindow.ShowInFront();
                return;
            }

            application.Shutdown();
        }

        using var tray = new TrayIcon(window.ShowLauncher, ShowSnippets, settingsWindow.ShowInFront, Quit)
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
            tray.Notify("クリップボードを監視できないため、コピーしたものが履歴に入りません。");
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

    /// <summary>
    /// アプリを開いた記録を開く。開けなかったら <c>null</c> を返す。
    /// </summary>
    /// <remarks>
    /// 無くても、アプリは名前で並んで開ける。使う人が困ることは無いので、知らせない。
    /// </remarks>
    private static AppUsage? OpenAppUsage()
    {
        try
        {
            return AppUsage.Open(AppUsagePath);
        }
        catch (AppUsageException error)
        {
            Trace.TraceError($"アプリを開いた記録を開けない: {error}");
            return null;
        }
    }

    private static void Finish(LauncherAction action, IntPtr previousWindow, Action showSnippets)
    {
        switch (action)
        {
            case LauncherAction.OpenApplication open:
                Open(open.Application);
                break;

            case LauncherAction.OpenFolder open:
                Open(open.Folder);
                break;

            case LauncherAction.PasteClipboard:
                PasteInto(previousWindow);
                break;

            case LauncherAction.OpenSnippetManager:
                showSnippets();
                break;

            case LauncherAction.Perform perform:
                Perform(perform.Command);
                break;
        }
    }

    /// <summary>
    /// OS の操作を行う。行えないときは、理由を表示する。
    /// </summary>
    private static void Perform(SystemCommand command)
    {
        try
        {
            SystemControl.Perform(command);
        }
        catch (Win32Exception error)
        {
            Trace.TraceError($"{command}を行えない: {error}");
            MessageBox.Show(
                error.Message, $"「{command.Name()}」を行えませんでした", MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// アプリを開く。開けないときは、理由を表示する。
    /// </summary>
    private static void Open(LauncherApplication app)
    {
        try
        {
            ShellApps.Open(app.Id);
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
    /// フォルダをエクスプローラーで開く。開けないときは、理由を表示する。
    /// </summary>
    private static void Open(LauncherFolder folder)
    {
        try
        {
            FolderOpener.Open(folder.Path);
        }
        catch (Exception error) when (error is FolderOpener.FolderProblemException or Win32Exception)
        {
            Trace.TraceError($"フォルダを開けない: {error}");
            MessageBox.Show(
                $"{folder.Path}\n\n{error.Message}", $"「{folder.Name}」を開けませんでした", MessageBoxButton.OK,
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
            HistoryException.StorageCorrupted corrupted => CorruptedText(corrupted.message),
            HistoryException.StorageUnavailable unavailable => UnavailableText(unavailable.message),
            _ => error.ToString(),
        };

        MessageBox.Show(
            $"{path}\n\n{reason}", "履歴を開けないため、sode を終了します", MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static void ShowCannotOpenSnippets(string path, SnippetException error)
    {
        var reason = error switch
        {
            SnippetException.StorageCorrupted corrupted => CorruptedText(corrupted.message),
            SnippetException.StorageUnavailable unavailable => UnavailableText(unavailable.message),
            _ => error.ToString(),
        };

        MessageBox.Show(
            $"{path}\n\n{reason}\n\nファイルを直してから、sode を起動し直してください。履歴は、このまま使えます。",
            "スニペットを開けませんでした", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static string CorruptedText(string message) =>
        $"ファイルの内容が壊れているか、この版の sode では扱えない形式です。\n{message}";

    private static string UnavailableText(string message) =>
        $"ファイルを開けないか、読めません。\n{message}";
}
