import Foundation
import SodeCore
import os

/// ランチャーを出してから、何かを確定するか閉じるまでの状態。
///
/// 出すたびに `open()` を呼び、入力に応じて `setQuery(_:)` と選択を動かし、`confirm()` で確定する。
/// 確定せずに閉じるときは、何も呼ばなくてよい。
@MainActor
public final class Launcher {
    /// 入力が何を絞り込むか。
    public enum Mode: Equatable, Sendable {
        /// 最初の状態。入力はアプリを絞り込み、キーワードで他の状態に入る。
        case root

        /// クリップボード履歴の一覧。
        case history

        /// スニペットの一覧。
        case snippets
    }

    /// 最初の状態で打って確定すると、`mode` に入る語。
    public struct Keyword: Equatable, Sendable {
        public let word: String
        public let mode: Mode
    }

    /// 一覧の 1 行。
    public enum Row {
        case keyword(Keyword)
        case application(Application)
        case entry(Entry)
        case snippet(Snippet)

        /// スニペットの管理を開く。スニペットが 1 つも無いときに、スニペットの代わりに並ぶ。
        case snippetManager

        /// 入力を式として計算した結果。
        case calculation(Calculation)

        /// 入力は式だが、結果を出せない。確定できない。
        case calculationFailure(CalculationFailure)

        case systemCommand(SystemCommand)
    }

    /// 式の結果を出せない理由。
    public enum CalculationFailure: Equatable, Sendable {
        /// 0 で割っている。
        case divisionByZero

        /// 数か、計算の途中の値が、扱える範囲を超えている。
        case outOfRange
    }

    /// 一覧に行が無い理由。
    public enum EmptyReason: Equatable, Sendable {
        /// 今の `mode` に、選べるものが 1 つも無い。
        case noItems

        /// 入力に一致するものが無い。
        case noMatch

        /// 今の `mode` で選ぶものの保存先を、開けなかった。
        case unavailable
    }

    /// `confirm()` の結果、呼び出し側が続けて行うこと。
    public enum Outcome: Equatable, Sendable {
        /// 何も確定していない。ランチャーは出したままにする。
        case nothing

        /// `mode` が変わり、入力が空になった。ランチャーは出したままにする。
        case enteredMode

        /// ランチャーを閉じる。`Action` があるときは、閉じた後にそれを行う。
        case finished(Action?)
    }

    /// ランチャーを閉じた後に行うこと。
    public enum Action: Equatable, Sendable {
        /// このアプリを開く。
        case openApplication(Application)

        /// クリップボードの内容を、使っていたアプリに貼り付ける。
        case pasteClipboard

        /// スニペットの管理を開く。
        case openSnippetManager

        /// OS の操作を行う。
        case perform(SystemCommand)
    }

    /// 最初の状態で使えるキーワード。
    public static let keywords = [
        Keyword(word: "cb", mode: .history),
        Keyword(word: "sp", mode: .snippets),
    ]

    public private(set) var mode = Mode.root

    public private(set) var query = ""

    public private(set) var rows: [Row] = []

    /// 選ばれている行の `rows` での位置。`rows` が空の間は `nil`。
    public private(set) var selectedIndex: Int?

    /// `rows` が空の理由。空でない間は `nil`。
    public private(set) var emptyReason: EmptyReason?

    /// 最後の `confirm()` で、選ばれている履歴の項目を確定できなかった理由。
    /// 選択か入力を変えるか、`open()` を呼ぶと `nil` に戻る。
    public private(set) var confirmationFailure: HistoryPicker.ConfirmationFailure?

    private let applications: any ApplicationCatalog
    private let historyPicker: HistoryPicker
    private let snippets: Snippets?
    private let appUsage: AppUsage?
    private let pasteboard: any Pasteboard
    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "launcher")

    /// アプリは `applications` から、履歴の項目は `history` から、スニペットは `snippets` から並べる。
    /// 確定した履歴の項目・スニペットの本文・式の結果は `pasteboard` に書く。
    ///
    /// `snippets` は、開けなかったときに `nil` を渡す。スニペットの一覧は、使えないことを示す。
    ///
    /// 確定したアプリは `appUsage` に記録し、よく開くものを上に並べる。開けなかったときは `nil` を渡す。
    /// アプリは、名前だけで並ぶ。
    public init(
        applications: any ApplicationCatalog, history: History, snippets: Snippets?,
        appUsage: AppUsage?, pasteboard: any Pasteboard
    ) {
        self.applications = applications
        self.historyPicker = HistoryPicker(history: history, pasteboard: pasteboard)
        self.snippets = snippets
        self.appUsage = appUsage
        self.pasteboard = pasteboard

        enter(.root)
    }

    /// 最初の状態にして、入力を空にする。アプリの探し直しも始める。
    public func open() {
        // 入れたばかりのアプリは、打ち終える頃には並ぶ。出すのを探し終わるまで待たせない。
        applications.reload()

        enter(.root)
    }

    /// 入力を `query` にして、一覧を絞り直し、先頭を選ぶ。
    ///
    /// 最初の状態では、アプリを名前で絞り、よく開くものを上に並べる。入力が空の間はアプリを並べず、キーワードを並べる。
    /// 入力がキーワードそのもののときは、そのキーワードをアプリより上に並べる。
    /// 入力が式のときは、その結果か、結果を出せない理由を、先頭に並べる。
    /// 履歴の一覧では、履歴の検索で絞る。
    /// スニペットの一覧では、そのときのスニペットを、名前と本文の検索で絞る。
    /// スニペットが 1 つも無いときは、入力によらず、管理を開く行だけを並べる。
    public func setQuery(_ query: String) {
        self.query = query
        confirmationFailure = nil

        switch mode {
        case .root:
            rows = rootRows(for: query)
            emptyReason = rows.isEmpty ? .noMatch : nil

        case .history:
            historyPicker.setQuery(query)
            rows = historyPicker.entries.map(Row.entry)
            emptyReason =
                switch historyPicker.emptyReason {
                case .noHistory: .noItems
                case .noMatch: .noMatch
                case nil: nil
                }

        case .snippets:
            guard let snippets else {
                rows = []
                emptyReason = .unavailable
                break
            }

            let matched = snippets.search(query: query)
            if matched.isEmpty, snippets.all().isEmpty {
                rows = [.snippetManager]
            } else {
                rows = matched.map(Row.snippet)
            }
            emptyReason = rows.isEmpty ? .noMatch : nil
        }

        selectedIndex = rows.isEmpty ? nil : 0
    }

    /// 選択を 1 つ下の行へ動かす。最後の行を選んでいるときは動かない。
    public func selectNext() {
        guard let selectedIndex else { return }

        select(at: selectedIndex + 1)
    }

    /// 選択を 1 つ上の行へ動かす。先頭の行を選んでいるときは動かない。
    public func selectPrevious() {
        guard let selectedIndex else { return }

        select(at: selectedIndex - 1)
    }

    /// `rows` の `index` の位置の行を選ぶ。範囲の外のときは何もしない。
    public func select(at index: Int) {
        guard rows.indices.contains(index) else { return }

        selectedIndex = index
        confirmationFailure = nil
    }

    /// 選ばれている行を確定する。行が無いときは、何もせずに `.nothing` を返す。
    ///
    /// 履歴の項目は、返す前にクリップボードに入り、履歴の先頭に移っている。ファイルがもう無いなど、
    /// 確定できない項目のときは、何も変えずに `.nothing` を返し、理由が `confirmationFailure` に入る。
    /// スニペットは、返す前に、本文がクリップボードに入っている。履歴には入らない。
    /// 式の結果は、返す前に、桁区切りの無い数でクリップボードに入っている。
    /// 結果を出せない式の行は確定できず、`.nothing` を返す。
    public func confirm() -> Outcome {
        guard let selectedIndex else { return .nothing }

        switch rows[selectedIndex] {
        case .keyword(let keyword):
            enter(keyword.mode)
            return .enteredMode

        case .application(let application):
            recordOpening(id: application.url.path)
            return .finished(.openApplication(application))

        case .systemCommand(let command):
            recordOpening(id: command.usageID)
            return .finished(.perform(command))

        case .entry:
            historyPicker.select(at: selectedIndex)
            do {
                return try historyPicker.confirm() == nil ? .nothing : .finished(.pasteClipboard)
            } catch {
                confirmationFailure = error
                return .nothing
            }

        case .snippet(let snippet):
            pasteboard.setPlainText(snippet.body, excludedFromHistory: true)
            return .finished(.pasteClipboard)

        case .snippetManager:
            return .finished(.openSnippetManager)

        case .calculation(let calculation):
            pasteboard.setPlainText(calculation.value)
            return .finished(nil)

        case .calculationFailure:
            return .nothing
        }
    }

    /// 入力が空のときに、最初の状態へ戻る。戻ったら `true`。
    ///
    /// 入力が残っているときと、最初の状態にいるときは、何もせずに `false` を返す。
    public func leaveMode() -> Bool {
        guard mode != .root, query.isEmpty else { return false }

        enter(.root)
        return true
    }

    private func enter(_ mode: Mode) {
        self.mode = mode

        setQuery("")
    }

    private func rootRows(for query: String) -> [Row] {
        let word = query.trimmingCharacters(in: .whitespaces)
        if word.isEmpty {
            return Self.keywords.map(Row.keyword)
        }

        let keywords = Self.keywords.filter { $0.word.caseInsensitiveCompare(word) == .orderedSame }

        // 同じ強さで一致したときは、この並びのまま出る。
        let candidates =
            applications.applications.map {
                (row: Row.application($0), candidate: AppCandidate(id: $0.url.path, names: $0.names))
            }
            + SystemCommand.allCases.map {
                (row: Row.systemCommand($0), candidate: AppCandidate(id: $0.usageID, names: $0.names))
            }

        return calculationRows(for: query) + keywords.map(Row.keyword)
            + rank(candidates.map(\.candidate), by: query).map { candidates[Int($0)].row }
    }

    private func rank(_ candidates: [AppCandidate], by query: String) -> [UInt64] {
        guard let appUsage else {
            return rankByName(query: query, candidates: candidates.map(\.names))
        }

        return appUsage.rank(query: query, candidates: candidates, now: Date())
    }

    private func recordOpening(id: String) {
        do {
            try appUsage?.record(id: id, openedAt: Date())
        } catch {
            // 並びに効かないだけなので、アプリは開く。
            logger.error("アプリを開いたことを記録できない: \(String(describing: error), privacy: .public)")
        }
    }

    private func calculationRows(for query: String) -> [Row] {
        do {
            return [.calculation(try calculate(expression: query))]
        } catch CalculationError.DivisionByZero {
            return [.calculationFailure(.divisionByZero)]
        } catch CalculationError.OutOfRange {
            return [.calculationFailure(.outOfRange)]
        } catch {
            return []
        }
    }
}
