import AppKit
import Carbon.HIToolbox

/// ホットキーにするキーの組み合わせ。
public struct HotKey: Equatable, Sendable {
    /// ホットキーに使う修飾キー。`rawValue` は保存に使うので、変えない。
    public struct Modifiers: OptionSet, Hashable, Sendable {
        public let rawValue: Int

        public init(rawValue: Int) {
            self.rawValue = rawValue
        }

        public static let command = Modifiers(rawValue: 1 << 0)
        public static let option = Modifiers(rawValue: 1 << 1)
        public static let control = Modifiers(rawValue: 1 << 2)
        public static let shift = Modifiers(rawValue: 1 << 3)

        static let all: Modifiers = [.command, .option, .control, .shift]
    }

    /// 組み合わせをホットキーにできない理由。
    public enum Problem: Equatable, Sendable {
        /// 修飾キーを 1 つも含まない。
        case noModifier

        /// 修飾キーが ⇧ だけ。文字を打つ操作と区別できない。
        case shiftOnly
    }

    /// キーボード上の位置を表す仮想キーコード（`kVK_…`）。打つ文字は、キーボードの配列で変わる。
    public let keyCode: UInt16

    public let modifiers: Modifiers

    public init(keyCode: UInt16, modifiers: Modifiers) {
        self.keyCode = keyCode
        self.modifiers = modifiers
    }

    /// 既定のホットキー（⌥Space）。
    public static let standard = HotKey(keyCode: UInt16(kVK_Space), modifiers: .option)

    /// ホットキーにできない理由。できるときは `nil`。
    public var problem: Problem? {
        if modifiers.isEmpty { return .noModifier }
        if modifiers == .shift { return .shiftOnly }

        return nil
    }
}

extension HotKey {
    /// 「⌥Space」「⌃⌘V」のような表示。文字を打つキーは、`layout` でそのキーが打つ文字で表す。
    @MainActor
    public func displayString(layout: any KeyboardLayout) -> String {
        modifiers.symbols + keyLabel(layout: layout)
    }

    /// メニューの項目のキー（`NSMenuItem.keyEquivalent`）に使う文字。メニューで表せないキーでは `nil`。
    @MainActor
    public func menuKeyEquivalent(layout: any KeyboardLayout) -> String? {
        if let named = NamedKey.all[Int(keyCode)] { return named.menuCharacter }
        if Self.keypadKeyCodes.contains(Int(keyCode)) { return nil }

        return typedCharacter(layout: layout)?.lowercased()
    }

    /// 修飾キーとは別に、押すと fn の印が付くキー（ファンクションキーや矢印キー）か。
    var isFunctionKey: Bool {
        NamedKey.all[Int(keyCode)]?.isFunctionKey ?? false
    }

    @MainActor
    private func keyLabel(layout: any KeyboardLayout) -> String {
        if let named = NamedKey.all[Int(keyCode)] { return named.label }

        guard let character = typedCharacter(layout: layout) else { return "キー \(keyCode)" }

        // 「ß」のように大文字が 1 文字にならないものは、そのまま見せる。
        let upper = character.uppercased()
        let label = upper.count == 1 ? upper : character

        return Self.keypadKeyCodes.contains(Int(keyCode)) ? "テンキー \(label)" : label
    }

    /// `layout` でこのキーが打つ、目に見える文字。
    @MainActor
    private func typedCharacter(layout: any KeyboardLayout) -> String? {
        guard let character = layout.character(forKeyCode: keyCode),
            character.count == 1,
            character.unicodeScalars.allSatisfy({
                !$0.properties.isWhitespace && $0.properties.generalCategory != .control
            })
        else { return nil }

        return character
    }

    // 配列は、テンキーの「1」にも文字のキーの「1」と同じ文字を返す。
    private static let keypadKeyCodes: Set<Int> = [
        kVK_ANSI_Keypad0, kVK_ANSI_Keypad1, kVK_ANSI_Keypad2, kVK_ANSI_Keypad3, kVK_ANSI_Keypad4,
        kVK_ANSI_Keypad5, kVK_ANSI_Keypad6, kVK_ANSI_Keypad7, kVK_ANSI_Keypad8, kVK_ANSI_Keypad9,
        kVK_ANSI_KeypadDecimal, kVK_ANSI_KeypadMultiply, kVK_ANSI_KeypadPlus,
        kVK_ANSI_KeypadDivide, kVK_ANSI_KeypadMinus, kVK_ANSI_KeypadEquals, kVK_JIS_KeypadComma,
    ]
}

extension HotKey.Modifiers {
    /// イベントの修飾キーのうち、ホットキーに使うものだけを取る。
    public init(_ flags: NSEvent.ModifierFlags) {
        self = []

        if flags.contains(.command) { insert(.command) }
        if flags.contains(.option) { insert(.option) }
        if flags.contains(.control) { insert(.control) }
        if flags.contains(.shift) { insert(.shift) }
    }

    public var eventFlags: NSEvent.ModifierFlags {
        var flags: NSEvent.ModifierFlags = []

        if contains(.command) { flags.insert(.command) }
        if contains(.option) { flags.insert(.option) }
        if contains(.control) { flags.insert(.control) }
        if contains(.shift) { flags.insert(.shift) }

        return flags
    }

    /// Carbon の修飾キー（`cmdKey` などの和）のうち、ホットキーに使うものだけを取る。
    public init(carbonFlags: Int) {
        self = []

        if carbonFlags & cmdKey != 0 { insert(.command) }
        if carbonFlags & optionKey != 0 { insert(.option) }
        if carbonFlags & controlKey != 0 { insert(.control) }
        if carbonFlags & shiftKey != 0 { insert(.shift) }
    }

    public var carbonFlags: Int {
        var flags = 0

        if contains(.command) { flags |= cmdKey }
        if contains(.option) { flags |= optionKey }
        if contains(.control) { flags |= controlKey }
        if contains(.shift) { flags |= shiftKey }

        return flags
    }

    /// macOS がメニューで並べる順（⌃⌥⇧⌘）の記号。
    public var symbols: String {
        var symbols = ""

        if contains(.control) { symbols += "⌃" }
        if contains(.option) { symbols += "⌥" }
        if contains(.shift) { symbols += "⇧" }
        if contains(.command) { symbols += "⌘" }

        return symbols
    }
}

/// 文字を打たないキー。キーボードの配列によらず、同じ名前で表す。
private struct NamedKey {
    let label: String

    /// `NSMenuItem.keyEquivalent` でこのキーを表す文字。
    let menuCharacter: String?

    var isFunctionKey = false

    static let all: [Int: NamedKey] = {
        var keys: [Int: NamedKey] = [
            kVK_Space: NamedKey(label: "Space", menuCharacter: " "),
            kVK_Return: NamedKey(label: "↩", menuCharacter: "\r"),
            kVK_Tab: NamedKey(label: "⇥", menuCharacter: "\t"),
            kVK_Delete: NamedKey(label: "⌫", menuCharacter: "\u{8}"),
            kVK_Escape: NamedKey(label: "⎋", menuCharacter: "\u{1B}"),
            kVK_ANSI_KeypadEnter: NamedKey(label: "⌤", menuCharacter: "\u{3}"),
            kVK_ANSI_KeypadClear: NamedKey(
                label: "⌧", menuCharacter: function(NSClearLineFunctionKey)),
            kVK_JIS_Eisu: NamedKey(label: "英数", menuCharacter: nil),
            kVK_JIS_Kana: NamedKey(label: "かな", menuCharacter: nil),

            kVK_ForwardDelete: functionKey("⌦", NSDeleteFunctionKey),
            kVK_LeftArrow: functionKey("←", NSLeftArrowFunctionKey),
            kVK_RightArrow: functionKey("→", NSRightArrowFunctionKey),
            kVK_DownArrow: functionKey("↓", NSDownArrowFunctionKey),
            kVK_UpArrow: functionKey("↑", NSUpArrowFunctionKey),
            kVK_Home: functionKey("↖", NSHomeFunctionKey),
            kVK_End: functionKey("↘", NSEndFunctionKey),
            kVK_PageUp: functionKey("⇞", NSPageUpFunctionKey),
            kVK_PageDown: functionKey("⇟", NSPageDownFunctionKey),
            kVK_Help: functionKey("Help", NSHelpFunctionKey),
        ]

        let numbered = [
            kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10,
            kVK_F11, kVK_F12, kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19,
            kVK_F20,
        ]
        for (i, keyCode) in numbered.enumerated() {
            keys[keyCode] = functionKey("F\(i + 1)", NSF1FunctionKey + i)
        }

        return keys
    }()

    private static func functionKey(_ label: String, _ unicode: Int) -> NamedKey {
        NamedKey(label: label, menuCharacter: function(unicode), isFunctionKey: true)
    }

    private static func function(_ unicode: Int) -> String? {
        Unicode.Scalar(UInt32(unicode)).map { String(Character($0)) }
    }
}
