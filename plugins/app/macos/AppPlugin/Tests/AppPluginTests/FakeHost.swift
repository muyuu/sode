import Foundation
import SodePlugin

/// 渡された候補を覚え、設定をメモリの中だけに持つ。
@MainActor
final class FakeHost: PluginHost {
    let settings: any PluginSettings
    private(set) var items: [PluginItem] = []

    init(settings: any PluginSettings = FakeSettings()) {
        self.settings = settings
    }

    func setItems(_ items: [PluginItem]) {
        self.items = items
    }
}

final class FakeSettings: PluginSettings {
    private var values: [String: Data] = [:]

    func load<Value: Decodable>(_ type: Value.Type, for key: String) -> Value? {
        values[key].flatMap { try? JSONDecoder().decode(type, from: $0) }
    }

    @discardableResult
    func save<Value: Encodable>(_ value: Value, for key: String) -> Bool {
        values[key] = try? JSONEncoder().encode(value)
        return values[key] != nil
    }
}
