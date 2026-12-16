import SodeCore
import Testing

@Test func 名前の並びを_入力で絞って_一致の強い順の位置で受け取る() {
    let candidates = [["Xcode"], ["カレンダー", "Calendar"], ["Console"]]

    #expect(rankByName(query: "co", candidates: candidates) == [2, 0])
    #expect(rankByName(query: "カレ", candidates: candidates) == [1])
    #expect(rankByName(query: "", candidates: candidates) == [])
}
