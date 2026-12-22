import AppKit
import Carbon.HIToolbox
import SodeKit
import Testing

private func rowIndex(
    _ keyCode: Int, _ modifiers: NSEvent.ModifierFlags = .command, isRepeat: Bool = false
) throws -> Int? {
    let event = try #require(
        NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: modifiers, timestamp: 0,
            windowNumber: 0, context: nil, characters: "", charactersIgnoringModifiers: "",
            isARepeat: isRepeat, keyCode: UInt16(keyCode)))

    return LauncherRowKey.rowIndex(for: event)
}

@Test func コマンドと_1_から_9_は_上から数えた行を指す() throws {
    let keys = [
        kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4, kVK_ANSI_5,
        kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9,
    ]

    #expect(try keys.map { try rowIndex($0) } == Array(0..<9))
}

@Test func 行に添える数字は_1_から_9_で_10_行目からは無い() {
    #expect(LauncherRowKey.label(forRowAt: 0) == "1")
    #expect(LauncherRowKey.label(forRowAt: 8) == "9")
    #expect(LauncherRowKey.label(forRowAt: 9) == nil)
}

@Test func テンキーの数字でも_行を指す() throws {
    #expect(try rowIndex(kVK_ANSI_Keypad1, [.command, .numericPad]) == 0)
    #expect(try rowIndex(kVK_ANSI_Keypad9, [.command, .numericPad]) == 8)
}

@Test func ほかの修飾キーや_ほかのキーでは_行を指さない() throws {
    #expect(try rowIndex(kVK_ANSI_1, []) == nil)
    #expect(try rowIndex(kVK_ANSI_1, [.command, .shift]) == nil)
    #expect(try rowIndex(kVK_ANSI_1, .control) == nil)
    #expect(try rowIndex(kVK_ANSI_0) == nil)
    #expect(try rowIndex(kVK_ANSI_Comma) == nil)
}

@Test func 押し続けて繰り返されたキーでは_行を指さない() throws {
    #expect(try rowIndex(kVK_ANSI_1, isRepeat: true) == nil)
}
