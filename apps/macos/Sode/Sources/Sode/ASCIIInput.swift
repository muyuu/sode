import Carbon

/// 入力ソースを、一時的に英字のものにする。
@MainActor
final class ASCIIInput {
    private var previous: TISInputSource?

    /// 英字の入力ソースに切り替える。`end()` まで、切り替える前のものを覚えておく。
    ///
    /// 利用者は、この後も別の入力ソースに切り替えられる。`end()` の前に重ねて呼んでも、何も起きない。
    func begin() {
        guard previous == nil,
            let current = TISCopyCurrentKeyboardInputSource()?.takeRetainedValue(),
            let ascii = TISCopyCurrentASCIICapableKeyboardInputSource()?.takeRetainedValue()
        else { return }

        previous = current
        TISSelectInputSource(ascii)
    }

    /// `begin()` の前の入力ソースに戻す。切り替えていないときは、何も起きない。
    func end() {
        guard let previous else { return }

        self.previous = nil
        TISSelectInputSource(previous)
    }
}
