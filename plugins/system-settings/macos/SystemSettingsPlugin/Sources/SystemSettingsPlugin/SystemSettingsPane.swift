/// 「システム設定」の項目。
struct SystemSettingsPane {
    /// 項目を表示する拡張のバンドル ID。開く URL と、確定した記録に使う。
    let id: String

    let name: String

    /// `name` のほかに、絞り込みで一致させる名前。
    ///
    /// 「設定」や「settings」は入れない。設定アプリを探したときに、すべての項目が並ぶ。
    let otherNames: [String]

    private init(_ id: String, _ name: String, _ otherNames: String...) {
        self.id = id
        self.name = name
        self.otherNames = otherNames
    }

    /// 同じ強さで一致したときは、この順に並ぶ。
    static let all = [
        Self("com.apple.wifi-settings-extension", "Wi-Fi", "WiFi"),
        Self("com.apple.BluetoothSettings", "Bluetooth"),
        Self("com.apple.Network-Settings.extension", "ネットワーク", "Network"),
        Self("com.apple.NetworkExtensionSettingsUI.NESettingsUIExtension", "VPN"),
        Self("com.apple.Notifications-Settings.extension", "通知", "Notifications"),
        Self("com.apple.Sound-Settings.extension", "サウンド", "Sound"),
        Self("com.apple.Focus-Settings.extension", "集中モード", "Focus"),
        Self("com.apple.Screen-Time-Settings.extension", "スクリーンタイム", "Screen Time"),
        Self("com.apple.Appearance-Settings.extension", "外観", "Appearance"),
        Self("com.apple.Accessibility-Settings.extension", "アクセシビリティ", "Accessibility"),
        // macOS 26 より前は「コントロールセンター」。
        Self(
            "com.apple.ControlCenter-Settings.extension", "メニューバー", "Menu Bar", "コントロールセンター",
            "Control Center"),
        Self("com.apple.Siri-Settings.extension", "Siri"),
        Self("com.apple.Spotlight-Settings.extension", "Spotlight"),
        Self(
            "com.apple.settings.PrivacySecurity.extension", "プライバシーとセキュリティ",
            "Privacy & Security"),
        Self("com.apple.Desktop-Settings.extension", "デスクトップとDock", "Desktop & Dock"),
        Self("com.apple.Displays-Settings.extension", "ディスプレイ", "Displays"),
        Self("com.apple.Wallpaper-Settings.extension", "壁紙", "Wallpaper"),
        Self("com.apple.Battery-Settings.extension", "バッテリー", "Battery"),
        Self("com.apple.Lock-Screen-Settings.extension", "ロック画面", "Lock Screen"),
        Self("com.apple.Touch-ID-Settings.extension", "Touch IDとパスワード", "Touch ID & Password"),
        Self(
            "com.apple.Users-Groups-Settings.extension", "ユーザとグループ", "ユーザーとグループ",
            "Users & Groups"),
        Self(
            "com.apple.Internet-Accounts-Settings.extension", "インターネットアカウント",
            "Internet Accounts"),
        Self("com.apple.Keyboard-Settings.extension", "キーボード", "Keyboard"),
        Self("com.apple.Mouse-Settings.extension", "マウス", "Mouse"),
        Self("com.apple.Trackpad-Settings.extension", "トラックパッド", "Trackpad"),
        Self(
            "com.apple.Print-Scan-Settings.extension", "プリンタとスキャナ", "プリンターとスキャナー",
            "Printers & Scanners"),
        Self("com.apple.SystemProfiler.AboutExtension", "情報", "About"),
        Self(
            "com.apple.Software-Update-Settings.extension", "ソフトウェアアップデート", "Software Update"),
        Self("com.apple.settings.Storage", "ストレージ", "Storage"),
        Self(
            "com.apple.AirDrop-Handoff-Settings.extension", "AirDropおよび連係",
            "AirDrop & Continuity", "Handoff"),
        Self("com.apple.LoginItems-Settings.extension", "ログイン項目", "Login Items & Extensions"),
        Self("com.apple.Localization-Settings.extension", "言語と地域", "Language & Region"),
        Self("com.apple.Date-Time-Settings.extension", "日付と時刻", "Date & Time"),
        Self("com.apple.Sharing-Settings.extension", "共有", "Sharing"),
        Self("com.apple.Time-Machine-Settings.extension", "Time Machine"),
        Self("com.apple.Startup-Disk-Settings.extension", "起動ディスク", "Startup Disk"),
    ]
}
