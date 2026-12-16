import AppKit
import Carbon.HIToolbox
import Testing

@testable import SodeKit

/// キーコードごとに決めた文字を返す配列。
@MainActor
private struct FakeLayout: KeyboardLayout {
    var characters: [UInt16: String] = [:]

    func character(forKeyCode keyCode: UInt16) -> String? {
        characters[keyCode]
    }
}

private func hotKey(_ keyCode: Int, _ modifiers: HotKey.Modifiers) -> HotKey {
    HotKey(keyCode: UInt16(keyCode), modifiers: modifiers)
}

@Test func 既定は_オプションとスペース() {
    #expect(HotKey.standard == hotKey(kVK_Space, .option))
}

@Test func 修飾キーを含まない組み合わせは_設定できない() {
    #expect(hotKey(kVK_ANSI_V, []).problem == .noModifier)
    #expect(hotKey(kVK_F5, []).problem == .noModifier)
}

@Test func シフトだけの組み合わせは_設定できない() {
    #expect(hotKey(kVK_ANSI_V, .shift).problem == .shiftOnly)
}

@Test func シフト以外の修飾キーを含む組み合わせは_設定できる() {
    #expect(hotKey(kVK_Space, .option).problem == nil)
    #expect(hotKey(kVK_ANSI_V, [.control, .command]).problem == nil)
    #expect(hotKey(kVK_ANSI_V, [.shift, .command]).problem == nil)
}

@MainActor
@Test func 表示は_修飾キーを決まった順に並べ_キーの名前を続ける() {
    let layout = FakeLayout(characters: [UInt16(kVK_ANSI_V): "v"])

    #expect(hotKey(kVK_Space, .option).displayString(layout: layout) == "⌥Space")
    #expect(hotKey(kVK_ANSI_V, [.command, .control]).displayString(layout: layout) == "⌃⌘V")
    #expect(
        hotKey(kVK_ANSI_V, [.command, .shift, .option, .control]).displayString(layout: layout)
            == "⌃⌥⇧⌘V")
}

@MainActor
@Test func 文字を打たないキーは_配列によらない名前で表示する() {
    let layout = FakeLayout(characters: [UInt16(kVK_Return): "\r", UInt16(kVK_F5): "\u{10}"])

    #expect(hotKey(kVK_Return, .command).displayString(layout: layout) == "⌘↩")
    #expect(hotKey(kVK_F5, .control).displayString(layout: layout) == "⌃F5")
    #expect(hotKey(kVK_LeftArrow, .option).displayString(layout: layout) == "⌥←")
}

@MainActor
@Test func 文字を打つキーは_今の配列でそのキーが打つ文字で表示する() {
    let qwerty = FakeLayout(characters: [UInt16(kVK_ANSI_Semicolon): ";"])
    let dvorak = FakeLayout(characters: [UInt16(kVK_ANSI_Semicolon): "s"])

    #expect(hotKey(kVK_ANSI_Semicolon, .command).displayString(layout: qwerty) == "⌘;")
    #expect(hotKey(kVK_ANSI_Semicolon, .command).displayString(layout: dvorak) == "⌘S")
}

@MainActor
@Test func テンキーのキーは_文字のキーと区別して表示する() {
    let layout = FakeLayout(characters: [UInt16(kVK_ANSI_Keypad1): "1"])

    #expect(hotKey(kVK_ANSI_Keypad1, .command).displayString(layout: layout) == "⌘テンキー 1")
}

@MainActor
@Test func 配列から文字が分からないキーは_キーコードで表示する() {
    #expect(hotKey(kVK_JIS_Yen, .command).displayString(layout: FakeLayout()) == "⌘キー 93")
}

@MainActor
@Test func メニューのキーは_そのキーが打つ文字の小文字() {
    let layout = FakeLayout(characters: [UInt16(kVK_ANSI_V): "V"])

    #expect(hotKey(kVK_ANSI_V, .command).menuKeyEquivalent(layout: layout) == "v")
    #expect(hotKey(kVK_Space, .option).menuKeyEquivalent(layout: layout) == " ")
    #expect(hotKey(kVK_F1, .option).menuKeyEquivalent(layout: layout) == "\u{F704}")
}

@MainActor
@Test func メニューで表せないキーには_メニューのキーが無い() {
    let layout = FakeLayout(characters: [UInt16(kVK_ANSI_Keypad1): "1"])

    #expect(hotKey(kVK_JIS_Yen, .command).menuKeyEquivalent(layout: layout) == nil)
    #expect(hotKey(kVK_ANSI_Keypad1, .command).menuKeyEquivalent(layout: layout) == nil)
}

@Test func 修飾キーは_イベントの修飾キーと行き来できる() {
    let flags: NSEvent.ModifierFlags = [.command, .shift, .capsLock, .function]

    #expect(HotKey.Modifiers(flags) == [.command, .shift])
    #expect(HotKey.Modifiers([.control, .option]).eventFlags == [.control, .option])
}

@Test func 修飾キーは_Carbonの修飾キーと行き来できる() {
    #expect(HotKey.Modifiers(carbonFlags: cmdKey | shiftKey | alphaLock) == [.command, .shift])
    #expect(HotKey.Modifiers([.control, .option]).carbonFlags == controlKey | optionKey)
}
