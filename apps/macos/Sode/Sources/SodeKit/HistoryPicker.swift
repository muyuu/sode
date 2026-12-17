import Foundation
import SodeCore
import os

/// 履歴の一覧から 1 項目を選んで確定するまでの状態。
///
/// 一覧を出すたびに `open()` を呼び、入力に応じて検索語と選択を動かし、`confirm()` で確定する。
/// 確定せずに閉じるときは、何も呼ばなくてよい。
@MainActor
public final class HistoryPicker {
    /// 一覧に項目が無い理由。
    public enum EmptyReason: Sendable {
        /// 履歴に 1 件も無い。
        case noHistory

        /// 履歴はあるが、検索語に一致する項目が無い。
        case noMatch
    }

    /// 選ばれている項目を確定できない理由。
    public enum ConfirmationFailure: Error, Equatable {
        /// コピーされたファイルが、もう無い。`missing` は無いもののパスで、`total` は項目のファイルの数。
        case filesNotFound(missing: [String], total: Int)

        /// 画像のデータを、保存先から読めない。
        case imageUnreadable
    }

    private let history: History
    private let pasteboard: any Pasteboard
    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "picker")

    public private(set) var query = ""

    /// 検索語で絞った項目。新しい順。
    public private(set) var entries: [Entry] = []

    /// 選ばれている項目の `entries` での位置。`entries` が空の間は `nil`。
    public private(set) var selectedIndex: Int?

    /// `entries` が空の理由。空でない間は `nil`。
    public private(set) var emptyReason: EmptyReason?

    /// `history` の項目を選ぶ一覧を作る。確定した項目は `pasteboard` に書く。
    public init(history: History, pasteboard: any Pasteboard) {
        self.history = history
        self.pasteboard = pasteboard
    }

    /// 検索語を空にし、今の履歴の全項目を並べて、先頭を選ぶ。
    public func open() {
        setQuery("")
    }

    /// 一覧を `query` で絞り、先頭を選ぶ。語の区切り方と一致の条件は、履歴の検索と同じ。
    public func setQuery(_ query: String) {
        self.query = query

        entries = history.search(query: query)
        selectedIndex = entries.isEmpty ? nil : 0

        emptyReason =
            if !entries.isEmpty {
                nil
            } else if history.entries().isEmpty {
                .noHistory
            } else {
                .noMatch
            }
    }

    /// 選択を 1 つ古い項目へ動かす。最も古い項目を選んでいるときは動かない。
    public func selectNext() {
        guard let selectedIndex else { return }

        select(at: selectedIndex + 1)
    }

    /// 選択を 1 つ新しい項目へ動かす。最も新しい項目を選んでいるときは動かない。
    public func selectPrevious() {
        guard let selectedIndex else { return }

        select(at: selectedIndex - 1)
    }

    /// `entries` の `index` の位置の項目を選ぶ。範囲の外のときは何もしない。
    public func select(at index: Int) {
        guard entries.indices.contains(index) else { return }

        selectedIndex = index
    }

    /// 選ばれている項目を確定して返す。その項目の内容が、コピーしたときと同じ種類で
    /// クリップボードに入り、項目は履歴の先頭に移る。
    ///
    /// 選ばれている項目が無いときは、何もせずに `nil` を返す。
    /// 履歴の先頭に移せなかったときも、クリップボードには入れて、項目を返す。
    ///
    /// 失敗したときは、クリップボードも履歴も変わらない。ファイルが 1 つでも無いときは、
    /// 残りのファイルも書かずに失敗する。
    public func confirm() throws(ConfirmationFailure) -> Entry? {
        guard let selectedIndex else { return nil }
        let entry = entries[selectedIndex]

        // 先頭に移すのを、クリップボードの監視が気付くまで待つと、すぐに開き直した一覧が
        // 古い並びのままになる。監視が後から同じ内容を入れても、先頭にあるものを先頭に移すだけで、
        // 並びは変わらない。
        switch entry.content {
        case .text(let text):
            pasteboard.setPlainText(text)
            moveToFront { try history.add(text: text, copiedAt: $0) }

        case .image:
            let png: Data
            do {
                png = try history.imageData(id: entry.id)
            } catch {
                logger.error("画像を読めない: \(String(describing: error), privacy: .public)")
                throw .imageUnreadable
            }

            pasteboard.setImage(png: png)
            moveToFront { try history.addImage(png: png, copiedAt: $0) }

        case .files(let paths):
            let missing = paths.filter(Self.isMissing)
            guard missing.isEmpty else {
                throw .filesNotFound(missing: missing, total: paths.count)
            }

            pasteboard.setFiles(paths: paths)
            moveToFront { try history.addFiles(paths: paths, copiedAt: $0) }
        }

        return entry
    }

    private func moveToFront(_ add: (Date) throws -> Void) {
        do {
            try add(Date())
        } catch {
            logger.error("確定した項目を先頭に移せない: \(String(describing: error), privacy: .public)")
        }
    }

    /// 確かめられないだけのときは、無いとは言わない。リンクは、リンク先ではなくリンクがあるかを見る。
    private static func isMissing(_ path: String) -> Bool {
        var info = stat()

        return lstat(path, &info) != 0 && (errno == ENOENT || errno == ENOTDIR)
    }
}
