import Foundation

/// 設定の保存先。値は、プロパティリストに書けるもの。
public protocol PreferenceStorage {
    func object(forKey key: String) -> Any?

    func set(_ value: Any?, forKey key: String)
}

extension UserDefaults: PreferenceStorage {}

/// ランチャーを出すホットキーの保存。
public struct HotKeyStore {
    private static let key = "launcherHotKey"
    private static let keyCodeField = "keyCode"
    private static let modifiersField = "modifiers"

    private let storage: any PreferenceStorage

    public init(storage: any PreferenceStorage) {
        self.storage = storage
    }

    /// 保存してあるホットキー。保存していないとき、読めないとき、ホットキーにできない
    /// 組み合わせのときは、既定のホットキー。保存先は書き換えない。
    public func load() -> HotKey {
        guard let fields = storage.object(forKey: Self.key) as? [String: Any],
            let rawKeyCode = fields[Self.keyCodeField] as? Int,
            let keyCode = UInt16(exactly: rawKeyCode),
            let rawModifiers = fields[Self.modifiersField] as? Int
        else { return .standard }

        let modifiers = HotKey.Modifiers(rawValue: rawModifiers)
        guard modifiers.isSubset(of: .all) else { return .standard }

        let hotKey = HotKey(keyCode: keyCode, modifiers: modifiers)

        return hotKey.problem == nil ? hotKey : .standard
    }

    public func save(_ hotKey: HotKey) {
        storage.set(
            [
                Self.keyCodeField: Int(hotKey.keyCode),
                Self.modifiersField: hotKey.modifiers.rawValue,
            ], forKey: Self.key)
    }
}
