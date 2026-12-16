import Foundation
import SodeCore
import Testing

@Test func 保存先が無いときは_作って_スニペットの無い状態で開く() throws {
    let store = try TemporaryStore()

    let snippets = try Snippets.open(path: store.snippetsPath)

    #expect(snippets.all().isEmpty)
    #expect(FileManager.default.fileExists(atPath: store.snippetsPath))
}

@Test func 追加したスニペットを_名前の順に取得できる() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)

    let greeting = try snippets.add(name: " 挨拶 ", body: "お世話になっております。\n")
    let address = try snippets.add(name: "Address", body: "東京都")
    let signature = try snippets.add(name: "署名", body: "--\n名前")

    #expect(greeting.name == "挨拶")
    #expect(greeting.body == "お世話になっております。\n")
    #expect(Set([greeting.id, address.id, signature.id]).count == 3)
    #expect(snippets.all() == [address, greeting, signature])
}

@Test func 名前と本文を変えると_識別子を保ったまま並び直る() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let a = try snippets.add(name: "a", body: "1")
    let b = try snippets.add(name: "b", body: "2")

    let updated = try snippets.update(id: a.id, name: "c", body: "3")

    #expect(updated == Snippet(id: a.id, name: "c", body: "3"))
    #expect(snippets.all() == [b, updated])
}

@Test func スニペットを削除できる() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let a = try snippets.add(name: "a", body: "1")
    let b = try snippets.add(name: "b", body: "2")

    try snippets.remove(id: a.id)

    #expect(snippets.all() == [b])
}

@Test func 検索すると_名前か本文に語を含むスニペットだけを取得できる() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let address = try snippets.add(name: "住所", body: "東京都渋谷区")
    let office = try snippets.add(name: "会社の住所", body: "東京都港区")
    _ = try snippets.add(name: "Git", body: "git commit --amend")

    #expect(snippets.search(query: "住所") == [office, address])
    #expect(snippets.search(query: "渋谷 住所") == [address])
    #expect(snippets.search(query: "AMEND").map(\.name) == ["Git"])
    #expect(snippets.search(query: "") == snippets.all())
}

@Test func スニペットは_開き直しても_識別子を保って残る() throws {
    let store = try TemporaryStore()
    let before: [Snippet]
    do {
        let snippets = try Snippets.open(path: store.snippetsPath)
        _ = try snippets.add(name: "b", body: "2")
        _ = try snippets.add(name: "a", body: "1")
        before = snippets.all()
    }

    let reopened = try Snippets.open(path: store.snippetsPath)

    #expect(reopened.all() == before)
}

@Test func 名前か本文が空のスニペットは_追加も変更もできない() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let a = try snippets.add(name: "a", body: "1")

    #expect(throws: SnippetError.EmptyName) { try snippets.add(name: " ", body: "本文") }
    #expect(throws: SnippetError.EmptyBody) { try snippets.add(name: "名前", body: "") }
    #expect(throws: SnippetError.EmptyName) { try snippets.update(id: a.id, name: "", body: "1") }
    #expect(throws: SnippetError.EmptyBody) { try snippets.update(id: a.id, name: "a", body: "") }

    #expect(snippets.all() == [a])
}

@Test func 無いスニペットの変更と削除は_スニペットが無いエラーになる() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let a = try snippets.add(name: "a", body: "1")
    try snippets.remove(id: a.id)

    #expect(throws: SnippetError.SnippetNotFound) {
        try snippets.update(id: a.id, name: "a", body: "1")
    }
    #expect(throws: SnippetError.SnippetNotFound) { try snippets.remove(id: a.id) }
}

@Test func スニペットの保存先を読めないときは_保存先を使えないエラーになる() throws {
    let store = try TemporaryStore()

    let error = #expect(throws: SnippetError.self) {
        try Snippets.open(path: store.directory.path)
    }

    guard case .StorageUnavailable(let message) = error else {
        Issue.record("StorageUnavailable ではない: \(String(describing: error))")
        return
    }
    #expect(!message.isEmpty)
}

@Test func 履歴の保存先は_スニペットとして開けない() throws {
    let store = try TemporaryStore()
    _ = try History.open(path: store.path)

    let error = #expect(throws: SnippetError.self) {
        try Snippets.open(path: store.path)
    }

    guard case .StorageCorrupted = error else {
        Issue.record("StorageCorrupted ではない: \(String(describing: error))")
        return
    }
}

@Test func スニペットを_別のスレッドから同時に呼べる() async throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)

    await withTaskGroup(of: Void.self) { group in
        for i in 0..<50 {
            group.addTask {
                _ = try? snippets.add(name: "\(i)", body: "本文")
            }
        }
    }

    #expect(snippets.all().count == 50)
}
