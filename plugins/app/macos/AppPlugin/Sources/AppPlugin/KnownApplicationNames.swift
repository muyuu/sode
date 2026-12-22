/// バンドルに書かれていない、アプリの呼び名の表。
enum KnownApplicationNames {
    /// キーは、バンドル ID。
    private static let names = [
        "com.apple.systempreferences": [
            "システム設定", "設定", "環境設定", "System Settings", "Settings", "System Preferences",
            "Preferences", "Prefs",
        ]
    ]

    /// 表に無いアプリでは、空を返す。
    static func of(bundleIdentifier: String) -> [String] {
        names[bundleIdentifier] ?? []
    }
}
