import Foundation
import SodeCore

/// スニペットを追加・編集・削除する画面の状態。
///
/// 画面は、入力を `name` と `body` に書き、操作を呼んで、その後の状態を描く。
/// 編集した内容は、`save()` で保存する。未保存の変更があるまま他へ移る操作
/// （`select(_:)`・`startNew()`・`finishEditing()`）は、先に保存する。保存できなければ移らない。
@MainActor
public final class SnippetManager {
    /// 編集しているもの。
    public enum Editing: Equatable, Sendable {
        /// 保存してあるスニペット。
        case existing(SnippetId)

        /// まだ保存していない、追加するスニペット。
        case new
    }

    /// 保存や削除ができなかった理由。
    public enum Problem: Equatable, Sendable {
        /// 名前が空、または空白だけ。
        case emptyName

        /// 本文が空。
        case emptyBody

        /// 保存先を使えない。原因の説明を持つ。
        case storage(String)
    }

    /// 保存してあるスニペット。名前の順。
    public private(set) var snippets: [Snippet] = []

    /// 編集しているもの。何も編集していない間は `nil`。
    public private(set) var editing: Editing?

    /// 編集している名前。画面の入力をそのまま書く。
    public var name = "" {
        didSet { problem = nil }
    }

    /// 編集している本文。画面の入力をそのまま書く。
    public var body = "" {
        didSet { problem = nil }
    }

    /// 最後の保存か削除ができなかった理由。できたときと、入力を書き換えたときに `nil` に戻る。
    public private(set) var problem: Problem?

    /// 削除してよいかを確かめているスニペット。確かめていない間は `nil`。
    public private(set) var deletionCandidate: Snippet?

    private let store: Snippets

    /// 追加をやめたときに戻るスニペット。
    private var editedBeforeNew: SnippetId?

    /// `snippets` のスニペットを並べ、先頭のものを編集する。
    public init(snippets: Snippets) {
        store = snippets

        self.snippets = store.all()
        edit(self.snippets.first)
    }

    /// 保存していない入力があるか。
    public var hasUnsavedChanges: Bool {
        switch editing {
        case .existing(let id):
            guard let saved = snippets.first(where: { $0.id == id }) else { return false }

            return name != saved.name || body != saved.body

        case .new:
            return !name.isEmpty || !body.isEmpty

        case nil:
            return false
        }
    }

    /// `id` のスニペットを編集する。移れたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、移らずに `false` を返す。
    @discardableResult
    public func select(_ id: SnippetId) -> Bool {
        guard editing != .existing(id) else { return true }
        guard saveOrDiscardDraft() else { return false }

        edit(snippets.first { $0.id == id })
        return true
    }

    /// 追加するスニペットの編集を始める。始められたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、始めずに `false` を返す。
    /// 追加するスニペットは、`save()` するまで `snippets` に入らない。
    @discardableResult
    public func startNew() -> Bool {
        guard saveOrDiscardDraft() else { return false }

        if case .existing(let id) = editing {
            editedBeforeNew = id
        }
        editing = .new
        name = ""
        body = ""

        return true
    }

    /// 編集を終える。画面を閉じる前に呼ぶ。終えられたら `true`。
    ///
    /// 未保存の変更は、保存する。保存できなければ `false` を返し、理由が `problem` に入る。
    @discardableResult
    public func finishEditing() -> Bool {
        saveOrDiscardDraft()
    }

    /// 編集している名前と本文を保存する。保存できたら `true`。
    ///
    /// 名前は、前後の空白を落として保存され、`name` もその形になる。
    /// 保存できなければ `false` を返し、理由が `problem` に入る。入力は変わらない。
    @discardableResult
    public func save() -> Bool {
        guard let editing else { return true }

        do {
            let saved =
                switch editing {
                case .existing(let id): try store.update(id: id, name: name, body: body)
                case .new: try store.add(name: name, body: body)
                }

            snippets = store.all()
            edit(saved)
            return true
        } catch {
            problem = Self.problem(of: error)
            return false
        }
    }

    /// 入力を、保存してある名前と本文に戻す。追加するスニペットの編集は、やめる。
    public func revert() {
        switch editing {
        case .existing(let id):
            edit(snippets.first { $0.id == id })

        case .new:
            edit(snippets.first { $0.id == editedBeforeNew } ?? snippets.first)

        case nil:
            break
        }
    }

    /// 編集しているスニペットを削除してよいか、確かめ始める。
    ///
    /// 確かめている間は、`deletionCandidate` にそのスニペットが入る。
    /// `confirmDeletion()` か `cancelDeletion()` で終える。
    /// 追加するスニペットは、保存していないので、確かめずに編集をやめる。
    public func requestDeletion() {
        switch editing {
        case .existing(let id):
            deletionCandidate = snippets.first { $0.id == id }

        case .new:
            revert()

        case nil:
            break
        }
    }

    /// 確かめていたスニペットを削除する。削除できたら `true`。
    ///
    /// 削除した後は、その次に並んでいたスニペット（無ければ前のもの）を編集する。
    /// 未保存の変更は、保存せずに捨てる。
    /// 削除できなければ `false` を返し、理由が `problem` に入る。入力は変わらない。
    @discardableResult
    public func confirmDeletion() -> Bool {
        guard let candidate = deletionCandidate else { return false }
        deletionCandidate = nil

        do {
            try store.remove(id: candidate.id)
        } catch SnippetError.SnippetNotFound {
            // もう無いのなら、削除できたのと変わらない。
        } catch {
            problem = Self.problem(of: error)
            return false
        }

        let index = snippets.firstIndex { $0.id == candidate.id } ?? 0
        snippets = store.all()
        edit(snippets.indices.contains(index) ? snippets[index] : snippets.last)

        return true
    }

    /// 削除をやめる。
    public func cancelDeletion() {
        deletionCandidate = nil
    }

    /// 未保存の変更を保存する。何も書いていない追加は、やめる。
    private func saveOrDiscardDraft() -> Bool {
        if hasUnsavedChanges {
            return save()
        }

        if editing == .new {
            revert()
        }
        return true
    }

    private func edit(_ snippet: Snippet?) {
        editing = snippet.map { .existing($0.id) }
        name = snippet?.name ?? ""
        body = snippet?.body ?? ""
        problem = nil
    }

    private static func problem(of error: any Error) -> Problem {
        switch error {
        case SnippetError.EmptyName: .emptyName
        case SnippetError.EmptyBody: .emptyBody
        case SnippetError.StorageUnavailable(let message): .storage(message)
        case SnippetError.StorageCorrupted(let message): .storage(message)
        default: .storage(String(describing: error))
        }
    }
}
