import Carbon.HIToolbox
import Foundation

/// macOS のショートカット（Spotlight、入力ソースの切り替え、Mission Control など）。
/// 「システム設定」の「キーボードショートカット」で、割り当てと有効・無効を変えられるもの。
public enum SystemShortcuts {
    /// 今有効なショートカットのうち、ホットキーと同じ形の組み合わせ。
    @MainActor
    public static func enabled() -> [HotKey] {
        var copied: Unmanaged<CFArray>?
        guard CopySymbolicHotKeys(&copied) == noErr,
            let shortcuts = copied?.takeRetainedValue() as? [[String: Any]]
        else { return [] }

        return shortcuts.compactMap { shortcut in
            guard shortcut[kHISymbolicHotKeyEnabled as String] as? Bool == true,
                let keyCode = shortcut[kHISymbolicHotKeyCode as String] as? Int,
                let modifiers = shortcut[kHISymbolicHotKeyModifiers as String] as? Int
            else { return nil }

            return hotKey(keyCode: keyCode, carbonModifiers: modifiers)
        }
    }

    /// `CopySymbolicHotKeys` が返す 1 つのショートカットを、ホットキーと同じ形にする。
    /// ホットキーと重なりえないもの（キーの割り当てがない、地球儀キーを使う）は `nil`。
    static func hotKey(keyCode: Int, carbonModifiers: Int) -> HotKey? {
        guard let keyCode = UInt16(exactly: keyCode), keyCode != UInt16.max else { return nil }

        let hotKey = HotKey(
            keyCode: keyCode, modifiers: HotKey.Modifiers(carbonFlags: carbonModifiers))

        // fn の印は、ファンクションキーや矢印キーにはいつも付く。ほかのキーに付いているのは、
        // 地球儀キーと一緒に押すショートカット。
        let usesFunctionFlag = carbonModifiers & Int(kEventKeyModifierFnMask) != 0
        if usesFunctionFlag, !hotKey.isFunctionKey { return nil }

        return hotKey
    }
}
