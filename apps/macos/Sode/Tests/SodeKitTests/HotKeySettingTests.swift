import Carbon.HIToolbox
import Testing

@testable import SodeKit

private let controlCommandV = HotKey(keyCode: UInt16(kVK_ANSI_V), modifiers: [.control, .command])
private let commandSpace = HotKey(keyCode: UInt16(kVK_Space), modifiers: .command)

/// ホットキーの登録先の代わり。今登録されている組み合わせを覚える。
@MainActor
private final class FakeHotKeys {
    struct Refused: Error {}

    /// 登録されている間だけ持たれる。
    final class Registration {
        private let onRelease: @MainActor () -> Void

        init(onRelease: @escaping @MainActor () -> Void) {
            self.onRelease = onRelease
        }

        deinit {
            let onRelease = onRelease
            MainActor.assumeIsolated { onRelease() }
        }
    }

    private(set) var registered: [HotKey] = []

    /// 登録を断る組み合わせ。
    var refused: [HotKey] = []

    /// 新しい組み合わせを登録しようとしたときに、登録されていたもの。
    private(set) var registeredAtLastAttempt: [HotKey] = []

    func register(_ hotKey: HotKey) throws -> Any {
        registeredAtLastAttempt = registered

        if refused.contains(hotKey) || registered.contains(hotKey) { throw Refused() }

        registered.append(hotKey)

        return Registration { [weak self] in
            self?.registered.removeAll { $0 == hotKey }
        }
    }
}

@MainActor
private final class Fixture {
    let storage = FakePreferenceStorage()
    let hotKeys = FakeHotKeys()
    var systemShortcuts: [HotKey] = []
    var changeCount = 0

    private(set) lazy var setting: HotKeySetting = {
        let setting = HotKeySetting(
            store: HotKeyStore(storage: storage),
            systemShortcuts: { [unowned self] in systemShortcuts },
            register: { [hotKeys] in try hotKeys.register($0) })
        setting.onChange = { [unowned self] in changeCount += 1 }

        return setting
    }()

    var saved: HotKey { HotKeyStore(storage: storage).load() }
}

@MainActor
@Test func 有効にすると_保存してあるホットキーが効く() throws {
    let fixture = Fixture()
    HotKeyStore(storage: fixture.storage).save(controlCommandV)

    try fixture.setting.activate()

    #expect(fixture.setting.hotKey == controlCommandV)
    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [controlCommandV])
}

@MainActor
@Test func 有効にする前は_ホットキーは効かない() {
    let fixture = Fixture()

    #expect(fixture.setting.hotKey == .standard)
    #expect(!fixture.setting.isActive)
    #expect(fixture.hotKeys.registered.isEmpty)
}

@MainActor
@Test func 登録できないときは_有効にならず_設定は残る() {
    let fixture = Fixture()
    HotKeyStore(storage: fixture.storage).save(controlCommandV)
    fixture.hotKeys.refused = [controlCommandV]

    #expect(throws: FakeHotKeys.Refused.self) { try fixture.setting.activate() }

    #expect(!fixture.setting.isActive)
    #expect(fixture.setting.hotKey == controlCommandV)
    #expect(fixture.saved == controlCommandV)
}

@MainActor
@Test func 変えると_新しいホットキーだけが効き_保存される() throws {
    let fixture = Fixture()
    try fixture.setting.activate()

    try fixture.setting.change(to: controlCommandV)

    #expect(fixture.setting.hotKey == controlCommandV)
    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [controlCommandV])
    #expect(fixture.saved == controlCommandV)
    #expect(fixture.changeCount == 1)
}

@MainActor
@Test func 変えるときは_新しいものを登録できてから_前のものを外す() throws {
    let fixture = Fixture()
    try fixture.setting.activate()

    try fixture.setting.change(to: controlCommandV)

    #expect(fixture.hotKeys.registeredAtLastAttempt == [.standard])
}

@MainActor
@Test func 登録できなかった組み合わせには変わらず_前のホットキーが効いたまま() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    fixture.hotKeys.refused = [controlCommandV]

    #expect {
        try fixture.setting.change(to: controlCommandV)
    } throws: { error in
        guard case HotKeySetting.ChangeError.notRegistered(let reason) = error else { return false }
        return reason is FakeHotKeys.Refused
    }

    #expect(fixture.setting.hotKey == .standard)
    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [.standard])
    #expect(fixture.saved == .standard)
    #expect(fixture.changeCount == 0)
}

@MainActor
@Test func 設定できない組み合わせには変わらず_登録も試さない() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    let plainV = HotKey(keyCode: UInt16(kVK_ANSI_V), modifiers: [])

    #expect {
        try fixture.setting.change(to: plainV)
    } throws: { error in
        guard case HotKeySetting.ChangeError.invalid(.noModifier) = error else { return false }
        return true
    }

    #expect(fixture.setting.hotKey == .standard)
    #expect(fixture.hotKeys.registered == [.standard])
}

@MainActor
@Test func macOSのショートカットが使っている組み合わせには変わらない() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    fixture.systemShortcuts = [commandSpace]

    #expect {
        try fixture.setting.change(to: commandSpace)
    } throws: { error in
        guard case HotKeySetting.ChangeError.usedBySystem = error else { return false }
        return true
    }

    #expect(fixture.setting.hotKey == .standard)
    #expect(fixture.hotKeys.registered == [.standard])
    #expect(fixture.saved == .standard)
}

@MainActor
@Test func 今のホットキーに変えても_何も起きない() throws {
    let fixture = Fixture()
    try fixture.setting.activate()

    try fixture.setting.change(to: .standard)

    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [.standard])
    #expect(fixture.changeCount == 0)
}

@MainActor
@Test func 止めている間は_ホットキーは効かず_設定は残る() throws {
    let fixture = Fixture()
    try fixture.setting.activate()

    fixture.setting.suspend()

    #expect(!fixture.setting.isActive)
    #expect(fixture.hotKeys.registered.isEmpty)
    #expect(fixture.setting.hotKey == .standard)
}

@MainActor
@Test func 止めた後に有効にすると_前のホットキーが効く() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    fixture.setting.suspend()

    try fixture.setting.activate()

    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [.standard])
}

@MainActor
@Test func 止めている間に今のホットキーを選び直すと_そのホットキーが効く() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    fixture.setting.suspend()

    try fixture.setting.change(to: .standard)

    #expect(fixture.setting.isActive)
    #expect(fixture.hotKeys.registered == [.standard])
}

@MainActor
@Test func 止めている間に変えると_新しいホットキーが効く() throws {
    let fixture = Fixture()
    try fixture.setting.activate()
    fixture.setting.suspend()

    try fixture.setting.change(to: controlCommandV)
    try fixture.setting.activate()

    #expect(fixture.hotKeys.registered == [controlCommandV])
    #expect(fixture.saved == controlCommandV)
}

@MainActor
@Test func 有効なときにもう一度有効にしても_登録し直さない() throws {
    let fixture = Fixture()
    try fixture.setting.activate()

    try fixture.setting.activate()

    #expect(fixture.hotKeys.registered == [.standard])
}

@Test func macOSのショートカットは_ホットキーと同じ形で読める() {
    #expect(SystemShortcuts.hotKey(keyCode: kVK_Space, carbonModifiers: cmdKey) == commandSpace)
}

@Test func 割り当てのないショートカットは読まない() {
    #expect(SystemShortcuts.hotKey(keyCode: 65535, carbonModifiers: 0) == nil)
}

@Test func ファンクションキーのショートカットは_fnの印を除いて読める() {
    let fnFlag = Int(kEventKeyModifierFnMask)

    #expect(
        SystemShortcuts.hotKey(keyCode: kVK_UpArrow, carbonModifiers: controlKey | fnFlag)
            == HotKey(keyCode: UInt16(kVK_UpArrow), modifiers: .control))
}

@Test func 地球儀キーを使うショートカットは読まない() {
    let fnFlag = Int(kEventKeyModifierFnMask)

    #expect(
        SystemShortcuts.hotKey(keyCode: kVK_ANSI_F, carbonModifiers: controlKey | fnFlag) == nil)
}
