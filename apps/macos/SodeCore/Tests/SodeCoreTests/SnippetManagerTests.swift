import Foundation
import SodeCore
import Testing

@Test func スニペットの管理で編集して保存すると_共有している保存先に入る() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let a = try snippets.add(name: "a", body: "1")
    let manager = SnippetManager(snippets: snippets)

    #expect(manager.state().editing == .existing(id: a.id))

    manager.setBody(body: "2")
    #expect(manager.state().hasUnsavedChanges)
    #expect(manager.save())

    #expect(snippets.all() == [Snippet(id: a.id, name: "a", body: "2")])
    #expect(!manager.state().hasUnsavedChanges)
}

@Test func スニペットの管理で保存できないときは_理由が状態に入る() throws {
    let store = try TemporaryStore()
    let snippets = try Snippets.open(path: store.snippetsPath)
    let manager = SnippetManager(snippets: snippets)

    #expect(manager.startNew())
    manager.setName(name: "a")

    #expect(!manager.save())
    #expect(manager.state().problem == .emptyBody)
    #expect(manager.state().editing == .new)
}
