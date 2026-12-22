namespace Sode.Plugins;

/// <summary>
/// Windows の「設定」の項目。
/// </summary>
/// <param name="Id"><c>ms-settings:</c> に続ける名前。開く URI と、確定した記録に使う。</param>
/// <param name="Name">一覧に見せる名前。</param>
/// <param name="OtherNames">
/// <paramref name="Name"/> のほかに、絞り込みで一致させる名前。「設定」や「settings」は入れない。
/// 設定アプリを探したときに、すべての項目が並ぶ。
/// </param>
internal sealed record SystemSettingsPane(string Id, string Name, params string[] OtherNames)
{
    /// <summary>
    /// 同じ強さで一致したときは、この順に並ぶ。
    /// </summary>
    /// <remarks>
    /// URI は https://learn.microsoft.com/windows/apps/develop/launch/launch-settings-app にある。
    /// </remarks>
    public static IReadOnlyList<SystemSettingsPane> All { get; } =
    [
        // システム
        new("display", "ディスプレイ", "Display"),
        new("nightlight", "夜間モード", "夜間照明", "Night Light"),
        new("sound", "サウンド", "Sound"),
        new("notifications", "通知", "Notifications"),
        new("quiethours", "フォーカス", "集中モード", "Focus"),
        new("powersleep", "電源とスリープ", "電源とバッテリー", "Power & Sleep", "Power & Battery"),
        new("storagesense", "ストレージ", "Storage"),
        new("multitasking", "マルチタスク", "Multitasking"),
        new("clipboard", "クリップボード", "Clipboard"),
        new("remotedesktop", "リモート デスクトップ", "リモートデスクトップ", "Remote Desktop"),
        new("activation", "ライセンス認証", "Activation"),
        new("troubleshoot", "トラブルシューティング", "Troubleshoot"),
        new("recovery", "回復", "Recovery"),
        new("about", "バージョン情報", "About"),
        new("developers", "開発者向け", "For Developers"),

        // デバイス
        new("bluetooth", "Bluetooth"),
        new("printers", "プリンターとスキャナー", "Printers & Scanners"),
        new("mousetouchpad", "マウス", "Mouse"),
        new("devices-touchpad", "タッチパッド", "Touchpad"),
        new("easeofaccess-keyboard", "キーボード", "Keyboard"),
        new("typing", "入力", "Typing"),
        new("pen", "ペンと Windows Ink", "Pen & Windows Ink"),
        new("autoplay", "自動再生", "AutoPlay"),
        new("usb", "USB"),

        // ネットワーク
        new("network-status", "ネットワークとインターネット", "Network & Internet"),
        new("network-wifi", "Wi-Fi", "WiFi"),
        new("network-ethernet", "イーサネット", "Ethernet"),
        new("network-vpn", "VPN"),
        new("network-proxy", "プロキシ", "Proxy"),
        new("network-mobilehotspot", "モバイル ホットスポット", "モバイルホットスポット", "Mobile Hotspot"),
        new("network-airplanemode", "機内モード", "Airplane Mode"),

        // 見た目
        new("personalization-background", "背景", "壁紙", "Background", "Wallpaper"),
        new("personalization-colors", "色", "Colors"),
        new("themes", "テーマ", "Themes"),
        new("lockscreen", "ロック画面", "Lock Screen"),
        new("personalization-start", "スタート", "Start"),
        new("taskbar", "タスク バー", "タスクバー", "Taskbar"),
        new("fonts", "フォント", "Fonts"),

        // アプリ
        new("appsfeatures", "インストールされているアプリ", "アプリと機能", "Installed Apps", "Apps & Features"),
        new("defaultapps", "既定のアプリ", "Default Apps"),
        new("optionalfeatures", "オプション機能", "Optional Features"),
        new("startupapps", "スタートアップ アプリ", "スタートアップアプリ", "Startup Apps"),

        // アカウント
        new("yourinfo", "ユーザーの情報", "Your Info"),
        new("emailandaccounts", "メールとアカウント", "Email & Accounts"),
        new("signinoptions", "サインイン オプション", "サインインオプション", "Sign-in Options"),
        new("otherusers", "他のユーザー", "Other Users"),
        new("workplace", "職場または学校へのアクセス", "Access Work or School"),

        // 時刻と言語
        new("dateandtime", "日付と時刻", "Date & Time"),
        new("regionlanguage", "言語と地域", "Language & Region"),
        new("speech", "音声認識", "Speech"),

        // ゲーム
        new("gaming-gamebar", "ゲーム バー", "ゲームバー", "Game Bar"),
        new("gaming-gamemode", "ゲーム モード", "ゲームモード", "Game Mode"),

        // プライバシーと更新
        new("privacy", "プライバシーとセキュリティ", "Privacy & Security"),
        new("privacy-location", "位置情報", "Location"),
        new("privacy-webcam", "カメラ", "Camera"),
        new("privacy-microphone", "マイク", "Microphone"),
        new("findmydevice", "デバイスの検索", "Find My Device"),
        new("windowsdefender", "Windows セキュリティ", "Windowsセキュリティ", "Windows Security"),
        new("windowsupdate", "Windows Update", "WindowsUpdate"),
    ];
}
