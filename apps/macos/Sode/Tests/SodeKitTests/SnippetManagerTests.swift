import Foundation
import SQLite3
import SodeCore
import Testing

@testable import SodeKit

/// 捨てるときに消える保存先のスニペットと、その管理の画面の状態。
@MainActor
private final class Fixture {
    private let directory: URL
    private let path: String

    let snippets: Snippets
    let manager: SnippetManager

    /// (名前, 本文) を先頭から順に追加したスニペットで作る。
    init(_ pairs: [(String, String)] = []) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        path = directory.appendingPathComponent("snippets.db").path

        snippets = try Snippets.open(path: path)
        for (name, body) in pairs {
            _ = try snippets.add(name: name, body: body)
        }

        manager = SnippetManager(snippets: snippets)
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    var names: [String] { manager.snippets.map(\.name) }

    func id(of name: String) throws -> SnippetId {
        try #require(manager.snippets.first { $0.name == name }).id
    }

    /// 保存先の表の名前を変えて、書き込みを失敗させる。`false` で元に戻す。
    func breakStorage(_ isBroken: Bool = true) {
        var connection: OpaquePointer?
        sqlite3_open(path, &connection)
        defer { sqlite3_close(connection) }

        let sql =
            isBroken
            ? "ALTER TABLE snippets RENAME TO broken" : "ALTER TABLE broken RENAME TO snippets"
        sqlite3_exec(connection, sql, nil, nil, nil)
    }
}

// MARK: 一覧と選択

@MainActor
@Test func スニペットが無いときは_何も編集していない() throws {
    let fixture = try Fixture()

    #expect(fixture.manager.snippets.isEmpty)
    #expect(fixture.manager.editing == nil)
    #expect(!fixture.manager.hasUnsavedChanges)
}

@MainActor
@Test func スニペットが名前の順に並び_先頭を編集している() throws {
    let fixture = try Fixture([("b", "2"), ("a", "1")])

    #expect(fixture.names == ["a", "b"])
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "a")))
    #expect(fixture.manager.name == "a")
    #expect(fixture.manager.body == "1")
    #expect(!fixture.manager.hasUnsavedChanges)
}

@MainActor
@Test func 別のスニペットを選ぶと_その名前と本文を編集する() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2\n3")])

    #expect(fixture.manager.select(try fixture.id(of: "b")))

    #expect(fixture.manager.editing == .existing(try fixture.id(of: "b")))
    #expect(fixture.manager.name == "b")
    #expect(fixture.manager.body == "2\n3")
}

// MARK: 変更と保存

@MainActor
@Test func 名前か本文を書き換えると_未保存の変更がある() throws {
    let fixture = try Fixture([("a", "1")])

    fixture.manager.body = "1 と 2"
    #expect(fixture.manager.hasUnsavedChanges)

    fixture.manager.body = "1"
    #expect(!fixture.manager.hasUnsavedChanges)

    fixture.manager.name = "A"
    #expect(fixture.manager.hasUnsavedChanges)
}

@MainActor
@Test func 保存すると_スニペットが変わり_並び直り_未保存の変更が無くなる() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])
    let id = try fixture.id(of: "a")
    fixture.manager.name = " c "
    fixture.manager.body = "\t3\n"

    #expect(fixture.manager.save())

    #expect(fixture.snippets.all().map(\.name) == ["b", "c"])
    #expect(fixture.names == ["b", "c"])
    #expect(fixture.manager.editing == .existing(id))
    #expect(fixture.manager.name == "c")
    #expect(fixture.manager.body == "\t3\n")
    #expect(!fixture.manager.hasUnsavedChanges)
    #expect(fixture.manager.problem == nil)
}

@MainActor
@Test func 名前か本文が空のままでは保存できず_理由が分かり_入力は残る() throws {
    let fixture = try Fixture([("a", "1")])

    fixture.manager.name = "  "
    #expect(!fixture.manager.save())
    #expect(fixture.manager.problem == .emptyName)
    #expect(fixture.manager.name == "  ")

    fixture.manager.name = "b"
    fixture.manager.body = ""
    #expect(!fixture.manager.save())
    #expect(fixture.manager.problem == .emptyBody)
    #expect(fixture.manager.name == "b")
    #expect(fixture.manager.hasUnsavedChanges)

    #expect(fixture.snippets.all().map(\.name) == ["a"])
}

@MainActor
@Test func 書き換えると_前に保存できなかった理由は消える() throws {
    let fixture = try Fixture([("a", "1")])
    fixture.manager.body = ""
    _ = fixture.manager.save()

    fixture.manager.body = "2"

    #expect(fixture.manager.problem == nil)
}

@MainActor
@Test func 保存に失敗したときは_理由が分かり_入力は残り_直れば保存できる() throws {
    let fixture = try Fixture([("a", "1")])
    fixture.manager.name = "b"
    fixture.manager.body = "2"
    fixture.breakStorage()

    #expect(!fixture.manager.save())

    guard case .storage(let message) = fixture.manager.problem else {
        Issue.record("保存先のエラーではない: \(String(describing: fixture.manager.problem))")
        return
    }
    #expect(!message.isEmpty)
    #expect(fixture.manager.name == "b")
    #expect(fixture.manager.body == "2")
    #expect(fixture.manager.hasUnsavedChanges)
    #expect(fixture.names == ["a"])

    fixture.breakStorage(false)
    #expect(fixture.manager.save())
    #expect(fixture.names == ["b"])
    #expect(fixture.manager.problem == nil)
}

@MainActor
@Test func 変更を取り消すと_保存してある名前と本文に戻る() throws {
    let fixture = try Fixture([("a", "1")])
    fixture.manager.name = ""
    fixture.manager.body = "2"
    _ = fixture.manager.save()

    fixture.manager.revert()

    #expect(fixture.manager.name == "a")
    #expect(fixture.manager.body == "1")
    #expect(!fixture.manager.hasUnsavedChanges)
    #expect(fixture.manager.problem == nil)
}

// MARK: 未保存のまま離れる

@MainActor
@Test func 未保存の変更があるまま別のスニペットを選ぶと_保存してから移る() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])
    fixture.manager.body = "1 と 2"

    #expect(fixture.manager.select(try fixture.id(of: "b")))

    #expect(fixture.snippets.all().map(\.body) == ["1 と 2", "2"])
    #expect(fixture.manager.name == "b")
    #expect(!fixture.manager.hasUnsavedChanges)
}

@MainActor
@Test func 保存できない変更があるままでは_別のスニペットに移れない() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])
    let idOfA = try fixture.id(of: "a")
    fixture.manager.body = ""

    #expect(!fixture.manager.select(try fixture.id(of: "b")))

    #expect(fixture.manager.editing == .existing(idOfA))
    #expect(fixture.manager.body == "")
    #expect(fixture.manager.problem == .emptyBody)
}

@MainActor
@Test func 離れるときは_未保存の変更を保存し_保存できなければ離れられない() throws {
    let fixture = try Fixture([("a", "1")])

    #expect(fixture.manager.finishEditing())

    fixture.manager.body = "2"
    #expect(fixture.manager.finishEditing())
    #expect(fixture.snippets.all().map(\.body) == ["2"])

    fixture.manager.name = ""
    #expect(!fixture.manager.finishEditing())
    #expect(fixture.manager.problem == .emptyName)
}

// MARK: 追加

@MainActor
@Test func 追加を始めると_空の名前と本文を編集する() throws {
    let fixture = try Fixture([("a", "1")])

    #expect(fixture.manager.startNew())

    #expect(fixture.manager.editing == .new)
    #expect(fixture.manager.name == "")
    #expect(fixture.manager.body == "")
    #expect(!fixture.manager.hasUnsavedChanges)
    #expect(fixture.names == ["a"])
}

@MainActor
@Test func 追加したものを保存すると_スニペットが増え_それを編集している() throws {
    let fixture = try Fixture([("b", "2")])
    _ = fixture.manager.startNew()
    fixture.manager.name = "a"
    fixture.manager.body = "1"
    #expect(fixture.manager.hasUnsavedChanges)

    #expect(fixture.manager.save())

    #expect(fixture.names == ["a", "b"])
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "a")))
    #expect(!fixture.manager.hasUnsavedChanges)
}

@MainActor
@Test func 何も書いていない追加は_離れると無かったことになる() throws {
    let fixture = try Fixture([("a", "1")])
    _ = fixture.manager.startNew()

    #expect(fixture.manager.select(try fixture.id(of: "a")))

    #expect(fixture.names == ["a"])
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "a")))
    #expect(fixture.manager.problem == nil)
}

@MainActor
@Test func 何も書いていない追加は_保存できず_理由が分かる() throws {
    let fixture = try Fixture()
    _ = fixture.manager.startNew()

    #expect(!fixture.manager.save())

    #expect(fixture.manager.problem == .emptyName)
    #expect(fixture.manager.editing == .new)
}

@MainActor
@Test func 書きかけの追加があるまま追加を始めると_保存してから次を始める() throws {
    let fixture = try Fixture()
    _ = fixture.manager.startNew()
    fixture.manager.name = "a"
    fixture.manager.body = "1"

    #expect(fixture.manager.startNew())

    #expect(fixture.names == ["a"])
    #expect(fixture.manager.editing == .new)
    #expect(fixture.manager.name == "")
}

@MainActor
@Test func 書きかけの追加を取り消すと_追加をやめて_元のスニペットに戻る() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])
    _ = fixture.manager.select(try fixture.id(of: "b"))
    _ = fixture.manager.startNew()
    fixture.manager.name = "c"

    fixture.manager.revert()

    #expect(fixture.names == ["a", "b"])
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "b")))
    #expect(fixture.manager.name == "b")
    #expect(!fixture.manager.hasUnsavedChanges)
}

// MARK: 削除

@MainActor
@Test func 削除は_確認してから行う() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])

    fixture.manager.requestDeletion()
    #expect(fixture.manager.deletionCandidate?.name == "a")
    #expect(fixture.names == ["a", "b"])

    #expect(fixture.manager.confirmDeletion())
    #expect(fixture.manager.deletionCandidate == nil)
    #expect(fixture.snippets.all().map(\.name) == ["b"])
    #expect(fixture.names == ["b"])
}

@MainActor
@Test func 削除をやめると_何も変わらない() throws {
    let fixture = try Fixture([("a", "1")])
    fixture.manager.body = "2"
    fixture.manager.requestDeletion()

    fixture.manager.cancelDeletion()

    #expect(fixture.manager.deletionCandidate == nil)
    #expect(fixture.names == ["a"])
    #expect(fixture.manager.body == "2")
}

@MainActor
@Test func 削除すると_次のスニペットを編集し_最後のものを消すと前のものを編集する() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2"), ("c", "3")])
    _ = fixture.manager.select(try fixture.id(of: "b"))

    fixture.manager.requestDeletion()
    _ = fixture.manager.confirmDeletion()
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "c")))
    #expect(fixture.manager.name == "c")

    fixture.manager.requestDeletion()
    _ = fixture.manager.confirmDeletion()
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "a")))

    fixture.manager.requestDeletion()
    _ = fixture.manager.confirmDeletion()
    #expect(fixture.manager.editing == nil)
    #expect(fixture.manager.snippets.isEmpty)
}

@MainActor
@Test func 未保存の変更があっても_削除できる() throws {
    let fixture = try Fixture([("a", "1"), ("b", "2")])
    fixture.manager.body = ""

    fixture.manager.requestDeletion()
    #expect(fixture.manager.confirmDeletion())

    #expect(fixture.names == ["b"])
    #expect(fixture.manager.name == "b")
    #expect(!fixture.manager.hasUnsavedChanges)
    #expect(fixture.manager.problem == nil)
}

@MainActor
@Test func 書きかけの追加の削除は_確認なしで追加をやめる() throws {
    let fixture = try Fixture([("a", "1")])
    _ = fixture.manager.startNew()
    fixture.manager.name = "b"

    fixture.manager.requestDeletion()

    #expect(fixture.manager.deletionCandidate == nil)
    #expect(fixture.manager.editing == .existing(try fixture.id(of: "a")))
    #expect(fixture.names == ["a"])
}

@MainActor
@Test func 何も編集していないときの削除は_何もしない() throws {
    let fixture = try Fixture()

    fixture.manager.requestDeletion()

    #expect(fixture.manager.deletionCandidate == nil)
    #expect(!fixture.manager.confirmDeletion())
}

@MainActor
@Test func 削除に失敗したときは_理由が分かり_スニペットも入力も残る() throws {
    let fixture = try Fixture([("a", "1")])
    fixture.manager.body = "2"
    fixture.manager.requestDeletion()
    fixture.breakStorage()

    #expect(!fixture.manager.confirmDeletion())

    guard case .storage = fixture.manager.problem else {
        Issue.record("保存先のエラーではない: \(String(describing: fixture.manager.problem))")
        return
    }
    #expect(fixture.names == ["a"])
    #expect(fixture.manager.body == "2")
    #expect(fixture.manager.deletionCandidate == nil)
}
