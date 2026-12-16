import AppKit

/// クリップボード。
@MainActor
public protocol Pasteboard {
    /// 内容が書き換わるたびに変わる値。
    var changeCount: Int { get }

    /// 今の内容に付いている型の識別子。
    var typeIdentifiers: [String] { get }

    /// 今の内容のプレーンテキスト。テキストを含まないときは `nil`。
    var plainText: String? { get }

    /// 内容を、プレーンテキストの `text` だけに置き換える。
    func setPlainText(_ text: String)
}

extension NSPasteboard: Pasteboard {
    public var typeIdentifiers: [String] {
        types?.map(\.rawValue) ?? []
    }

    public var plainText: String? {
        string(forType: .string)
    }

    public func setPlainText(_ text: String) {
        clearContents()
        setString(text, forType: .string)
    }
}
