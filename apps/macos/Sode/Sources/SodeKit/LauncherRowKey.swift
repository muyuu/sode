import AppKit
import Carbon.HIToolbox

/// ランチャーの一覧の行を、上から数えた番号で確定するキー（⌘1〜⌘9）。
public enum LauncherRowKey {
    // 文字で見分けると、数字を打つのに ⇧ が要る配列（フランス語など）で効かない。
    private static let indices: [Int: Int] = [
        kVK_ANSI_1: 0, kVK_ANSI_2: 1, kVK_ANSI_3: 2,
        kVK_ANSI_4: 3, kVK_ANSI_5: 4, kVK_ANSI_6: 5,
        kVK_ANSI_7: 6, kVK_ANSI_8: 7, kVK_ANSI_9: 8,
        kVK_ANSI_Keypad1: 0, kVK_ANSI_Keypad2: 1, kVK_ANSI_Keypad3: 2,
        kVK_ANSI_Keypad4: 3, kVK_ANSI_Keypad5: 4, kVK_ANSI_Keypad6: 5,
        kVK_ANSI_Keypad7: 6, kVK_ANSI_Keypad8: 7, kVK_ANSI_Keypad9: 8,
    ]

    /// `event` が指す行の、0 から数えた位置。行を指すキーでなければ `nil`。行があるかどうかは見ない。
    ///
    /// 押し続けて繰り返されたものは `nil`。`cb` の行を確定した後、履歴の行まで続けて確定してしまうため。
    public static func rowIndex(for event: NSEvent) -> Int? {
        let modifiers = event.modifierFlags.intersection([.command, .option, .control, .shift])
        guard event.type == .keyDown, !event.isARepeat, modifiers == .command else { return nil }

        return indices[Int(event.keyCode)]
    }

    /// 0 から数えて `index` の位置の行に添える、その行を確定する数字。キーが無い行では `nil`。
    public static func label(forRowAt index: Int) -> String? {
        (0..<9).contains(index) ? "\(index + 1)" : nil
    }
}
