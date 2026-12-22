import Foundation
import Testing

@testable import SodeKit

@Test func 保存した値は_作り直しても読める() {
    let storage = FakePreferenceStorage()

    #expect(PluginPreferences(storage: storage).settings(for: "app").save(["a", "b"], for: "key"))

    let settings = PluginPreferences(storage: storage).settings(for: "app")
    #expect(settings.load([String].self, for: "key") == ["a", "b"])
}

@Test func 同じキーでも_プラグインごとに別の値になる() {
    let preferences = PluginPreferences(storage: FakePreferenceStorage())

    preferences.settings(for: "app").save(1, for: "key")
    preferences.settings(for: "folder").save(2, for: "key")

    #expect(preferences.settings(for: "app").load(Int.self, for: "key") == 1)
    #expect(preferences.settings(for: "folder").load(Int.self, for: "key") == 2)
}

@Test func 保存していない値と_読めない値は_無いものとして扱う() throws {
    let storage = FakePreferenceStorage()
    let settings = PluginPreferences(storage: storage).settings(for: "app")
    #expect(settings.load([String].self, for: "key") == nil)

    settings.save(1, for: "key")
    #expect(settings.load([String].self, for: "key") == nil)

    let key = try #require(storage.values.keys.first)
    for value in ["{", 1, ["a"]] as [Any] {
        storage.values[key] = value
        #expect(settings.load([String].self, for: "key") == nil, "\(value)")
    }
}

@Test func JSON_にできない値は_保存せず_前の値が残る() {
    let settings = PluginPreferences(storage: FakePreferenceStorage()).settings(for: "app")
    settings.save(1.5, for: "key")

    #expect(!settings.save(Double.infinity, for: "key"))

    #expect(settings.load(Double.self, for: "key") == 1.5)
}

@Test func 前の版のフォルダの登録が_引き継がれ_元の値も残る() {
    let storage = FakePreferenceStorage()
    storage.values = [
        "applicationFolders": ["/Users/someone/Tools"], "openFolders": [String](),
    ]

    let preferences = PluginPreferences(storage: storage)

    #expect(
        preferences.settings(for: "app").load([String].self, for: "folders")
            == ["/Users/someone/Tools"])
    #expect(preferences.settings(for: "folder").load([String].self, for: "folders") == [])
    #expect(storage.values["applicationFolders"] as? [String] == ["/Users/someone/Tools"])
}

@Test func 引き継いだ後に変えた登録は_作り直しても_前の版の登録に戻らない() {
    let storage = FakePreferenceStorage()
    storage.values = ["applicationFolders": ["/Users/someone/Tools"]]
    PluginPreferences(storage: storage).settings(for: "app").save([String](), for: "folders")

    let settings = PluginPreferences(storage: storage).settings(for: "app")

    #expect(settings.load([String].self, for: "folders") == [])
}

@Test func 前の版の登録が無いか読めないときは_何も引き継がない() {
    let storage = FakePreferenceStorage()
    storage.values = ["applicationFolders": "文字列"]

    let preferences = PluginPreferences(storage: storage)

    #expect(preferences.settings(for: "app").load([String].self, for: "folders") == nil)
    #expect(preferences.settings(for: "folder").load([String].self, for: "folders") == nil)
}

@Test func UserDefaults_に保存した値を読める() throws {
    let suite = "sode-tests-\(UUID().uuidString)"
    let defaults = try #require(UserDefaults(suiteName: suite))
    defer { defaults.removePersistentDomain(forName: suite) }

    PluginPreferences(storage: defaults).settings(for: "app").save(["a"], for: "key")

    let settings = PluginPreferences(storage: defaults).settings(for: "app")
    #expect(settings.load([String].self, for: "key") == ["a"])
}
