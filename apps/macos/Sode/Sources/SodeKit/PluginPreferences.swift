import Foundation
import SodePlugin

/// すべてのプラグインの設定。値は、プラグインとキーごとに、JSON の文字列で保存する。
public struct PluginPreferences {
    /// プラグインに分ける前の版の保存先と、同じ値を今置くところ。
    private static let movedFolders = [
        (from: "applicationFolders", pluginID: "app", key: "folders"),
        (from: "openFolders", pluginID: "folder", key: "folders"),
    ]

    private let storage: any PreferenceStorage

    /// 前の版で登録したフォルダが `storage` にあれば、プラグインの設定に写す。
    public init(storage: any PreferenceStorage) {
        self.storage = storage

        for moved in Self.movedFolders {
            let settings = StoredPluginSettings(pluginID: moved.pluginID, storage: storage)
            guard !settings.contains(moved.key),
                let paths = storage.object(forKey: moved.from) as? [String]
            else { continue }

            // 前の版に戻しても使えるよう、元の値は残す。
            settings.save(paths, for: moved.key)
        }
    }

    public func settings(for pluginID: String) -> any PluginSettings {
        StoredPluginSettings(pluginID: pluginID, storage: storage)
    }
}

private struct StoredPluginSettings: PluginSettings {
    let pluginID: String
    let storage: any PreferenceStorage

    func contains(_ key: String) -> Bool {
        storage.object(forKey: storageKey(key)) != nil
    }

    func load<Value: Decodable>(_ type: Value.Type, for key: String) -> Value? {
        guard let json = storage.object(forKey: storageKey(key)) as? String else { return nil }

        return try? JSONDecoder().decode(type, from: Data(json.utf8))
    }

    @discardableResult
    func save<Value: Encodable>(_ value: Value, for key: String) -> Bool {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        guard let json = try? encoder.encode(value) else { return false }

        storage.set(String(decoding: json, as: UTF8.self), forKey: storageKey(key))
        return true
    }

    private func storageKey(_ key: String) -> String {
        "plugins.\(pluginID).\(key)"
    }
}
