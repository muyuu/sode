@testable import SodeKit

@MainActor
final class FakePasteboard: Pasteboard {
    private(set) var changeCount = 0
    private(set) var typeIdentifiers: [String] = []
    private(set) var plainText: String?

    /// 他のアプリがコピーしたことにする。
    func copy(text: String?, types: [String] = ["public.utf8-plain-text"]) {
        changeCount += 1
        typeIdentifiers = types
        plainText = text
    }

    func setPlainText(_ text: String) {
        copy(text: text)
    }
}
