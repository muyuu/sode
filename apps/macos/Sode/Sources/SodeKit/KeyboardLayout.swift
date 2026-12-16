import Carbon.HIToolbox
import Foundation

/// キーボードの配列。キーの位置と、そのキーが打つ文字を結び付ける。
@MainActor
public protocol KeyboardLayout {
    /// 修飾キーなしで `keyCode`（仮想キーコード）のキーを押したときに打たれる文字。
    /// 配列がそのキーを知らないときは `nil`。文字を打たないキーでは、制御文字が返ることがある。
    func character(forKeyCode keyCode: UInt16) -> String?
}

/// 今選ばれている入力ソースの配列。入力ソースを切り替えると、返る文字も変わる。
public struct CurrentKeyboardLayout: KeyboardLayout {
    public init() {}

    public func character(forKeyCode keyCode: UInt16) -> String? {
        // かな漢字変換などの入力ソースは配列のデータを持たない。その下で使われている配列を取る。
        guard let source = TISCopyCurrentKeyboardLayoutInputSource()?.takeRetainedValue(),
            let property = TISGetInputSourceProperty(source, kTISPropertyUnicodeKeyLayoutData)
        else { return nil }

        let layoutData = Unmanaged<CFData>.fromOpaque(property).takeUnretainedValue() as Data

        var deadKeyState: UInt32 = 0
        var length = 0
        var characters = [UniChar](repeating: 0, count: 4)
        let status = layoutData.withUnsafeBytes { bytes in
            UCKeyTranslate(
                bytes.bindMemory(to: UCKeyboardLayout.self).baseAddress, keyCode,
                UInt16(kUCKeyActionDisplay), 0, UInt32(LMGetKbdType()),
                // アクセントを付けるためのキーも、待たずにその記号を返させる。
                OptionBits(kUCKeyTranslateNoDeadKeysBit), &deadKeyState, characters.count, &length,
                &characters)
        }
        guard status == noErr, length > 0 else { return nil }

        return String(utf16CodeUnits: characters, count: length)
    }
}
