@testable import SodeKit

@MainActor
final class FakePasteboard: Pasteboard {
    private(set) var changeCount = 0
    private(set) var typeIdentifiers: [String] = []
    private(set) var plainText: String?

    /// 今の内容が、履歴に残さない内容として書かれたか。
    private(set) var isExcludedFromHistory = false

    /// 他のアプリがコピーしたことにする。
    func copy(text: String?, types: [String] = ["public.utf8-plain-text"]) {
        changeCount += 1
        typeIdentifiers = types
        plainText = text
        isExcludedFromHistory = false
    }

    func setPlainText(_ text: String, excludedFromHistory: Bool) {
        copy(text: text)
        isExcludedFromHistory = excludedFromHistory
    }
}
