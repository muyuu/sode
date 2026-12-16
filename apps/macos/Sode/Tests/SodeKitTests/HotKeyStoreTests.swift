import Carbon.HIToolbox
import Foundation
import Testing

@testable import SodeKit

/// メモリの中だけにある保存先。
final class FakePreferenceStorage: PreferenceStorage {
    var values: [String: Any] = [:]

    func object(forKey key: String) -> Any? {
        values[key]
    }

    func set(_ value: Any?, forKey key: String) {
        values[key] = value
    }
}

private let controlCommandV = HotKey(keyCode: UInt16(kVK_ANSI_V), modifiers: [.control, .command])

@Test func 保存していないときは_既定を読む() {
    let store = HotKeyStore(storage: FakePreferenceStorage())

    #expect(store.load() == .standard)
}

@Test func 保存したホットキーは_同じ保存先から作り直しても読める() {
    let storage = FakePreferenceStorage()

    HotKeyStore(storage: storage).save(controlCommandV)

    #expect(HotKeyStore(storage: storage).load() == controlCommandV)
}

@Test func 保存した値は_プロパティリストに書ける形をしている() {
    let storage = FakePreferenceStorage()

    HotKeyStore(storage: storage).save(controlCommandV)

    #expect(storage.values.count == 1)
    #expect(
        storage.values.values.allSatisfy {
            PropertyListSerialization.propertyList($0, isValidFor: .binary)
        })
}

@Test func 読めない値のときは_既定を読む() throws {
    let unreadable: [Any] = [
        "文字列",
        ["keyCode": 9],
        ["modifiers": 5],
        ["keyCode": "9", "modifiers": 5],
        ["keyCode": -1, "modifiers": 5],
        ["keyCode": 70000, "modifiers": 5],
        ["keyCode": 9, "modifiers": 1 << 10],
    ]
    let storage = FakePreferenceStorage()
    HotKeyStore(storage: storage).save(controlCommandV)
    let key = try #require(storage.values.keys.first)

    for value in unreadable {
        storage.values[key] = value

        #expect(HotKeyStore(storage: storage).load() == .standard, "\(value)")
    }
}

@Test func 設定できない組み合わせが入っているときは_既定を読む() {
    let storage = FakePreferenceStorage()
    let store = HotKeyStore(storage: storage)

    store.save(HotKey(keyCode: UInt16(kVK_ANSI_V), modifiers: []))

    #expect(store.load() == .standard)
}

@Test func UserDefaultsに保存したホットキーを読める() throws {
    let suite = "sode-tests-\(UUID().uuidString)"
    let defaults = try #require(UserDefaults(suiteName: suite))
    defer { defaults.removePersistentDomain(forName: suite) }

    HotKeyStore(storage: defaults).save(controlCommandV)

    #expect(HotKeyStore(storage: defaults).load() == controlCommandV)
}
