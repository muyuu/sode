import SodeCore

extension Pasteboard {
    /// 内容を `content` に置き換える。
    public func write(_ content: ClipboardContent) {
        switch content {
        case .text(let text, let excludedFromHistory):
            setPlainText(text, excludedFromHistory: excludedFromHistory)
        case .image(let png):
            setImage(png: png)
        case .files(let paths):
            setFiles(paths: paths)
        }
    }
}

extension Launcher {
    /// 選ばれている行を確定する。クリップボードに書くものは `pasteboard` に書いて、確定を終える。
    ///
    /// `.writeClipboard` は返さない。それ以外は `confirm()` と同じ。
    @MainActor
    public func confirm(writingTo pasteboard: any Pasteboard) -> LauncherOutcome {
        let outcome = confirm()
        guard case .writeClipboard(let content) = outcome else { return outcome }

        // macOS のクリップボードへの書き込みは失敗しない。
        pasteboard.write(content)
        return completeConfirmation(clipboardWritten: true)
    }
}
