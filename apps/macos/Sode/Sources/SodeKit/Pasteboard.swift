import AppKit

/// 監視する先のクリップボード。
@MainActor
public protocol Pasteboard {
    /// 内容が書き換わるたびに変わる値。
    var changeCount: Int { get }

    /// 今の内容に付いている型の識別子。
    var typeIdentifiers: [String] { get }

    /// 今の内容のプレーンテキスト。テキストを含まないときは `nil`。
    var plainText: String? { get }
}

extension NSPasteboard: Pasteboard {
    public var typeIdentifiers: [String] {
        types?.map(\.rawValue) ?? []
    }

    public var plainText: String? {
        string(forType: .string)
    }
}
