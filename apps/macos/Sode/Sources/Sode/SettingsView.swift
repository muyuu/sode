import AppKit
import SodeKit

/// 設定のウインドウの中身。
@MainActor
final class SettingsView: NSView {
    private enum Message {
        case none
        case info(String)
        case warning(String)
    }

    private let hotKeySetting: HotKeySetting
    private let layout: any KeyboardLayout

    private let recorder: HotKeyRecorderButton
    private let resetButton = NSButton(title: "", target: nil, action: nil)
    private let messageLabel = NSTextField(wrappingLabelWithString: "")

    private var message = Message.none

    init(hotKeySetting: HotKeySetting, layout: any KeyboardLayout) {
        self.hotKeySetting = hotKeySetting
        self.layout = layout
        recorder = HotKeyRecorderButton(hotKey: hotKeySetting.hotKey, layout: layout)

        super.init(frame: .zero)

        setUpContent()

        recorder.onRecordingChange = { [weak self] isRecording in
            self?.recordingChanged(isRecording)
        }
        recorder.onRecord = { [weak self] hotKey in
            self?.change(to: hotKey) ?? false
        }

        render()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()

        // 起動時に登録できなかったことを、開いたときに伝える。
        render()
    }

    private func setUpContent() {
        let title = NSTextField(labelWithString: "ランチャーを出すホットキー:")

        recorder.widthAnchor.constraint(greaterThanOrEqualToConstant: 130).isActive = true

        resetButton.title = "既定に戻す（\(HotKey.standard.displayString(layout: layout))）"
        resetButton.bezelStyle = .rounded
        resetButton.target = self
        resetButton.action = #selector(resetToStandard)

        let row = NSStackView(views: [title, recorder, resetButton])
        row.orientation = .horizontal
        row.alignment = .firstBaseline
        row.spacing = 8

        messageLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)

        let note = NSTextField(
            wrappingLabelWithString: """
                欄を押してから、使いたいキーの組み合わせを押します。Esc で取り消します。
                他のアプリが同じ組み合わせを使っていると、設定できても効かないことがあります。\
                その組み合わせを押しても欄に入らないときも、他のアプリが使っています。
                """)
        note.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        note.textColor = .secondaryLabelColor

        let column = NSStackView(views: [row, messageLabel, note])
        column.orientation = .vertical
        column.alignment = .leading
        column.spacing = 10
        column.translatesAutoresizingMaskIntoConstraints = false
        addSubview(column)

        NSLayoutConstraint.activate([
            column.topAnchor.constraint(equalTo: topAnchor, constant: 20),
            column.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 20),
            column.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -20),
            column.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -20),
            widthAnchor.constraint(equalToConstant: 520),

            // メッセージが出たり消えたりしても、ウインドウの大きさを変えない。
            messageLabel.heightAnchor.constraint(greaterThanOrEqualToConstant: 30),
            messageLabel.widthAnchor.constraint(equalTo: column.widthAnchor),
            note.widthAnchor.constraint(equalTo: column.widthAnchor),
        ])
    }

    private func recordingChanged(_ isRecording: Bool) {
        if isRecording {
            // 今のホットキーも欄に入れられるように、ランチャーには届かなくする。
            hotKeySetting.suspend()
            message = .none
        } else {
            try? hotKeySetting.activate()

            if case .warning = message { message = .none }
        }

        render()
    }

    /// ホットキーを変える。変えられたかを返す。変えられなかったときは、理由を見せる。
    private func change(to hotKey: HotKey) -> Bool {
        let name = hotKey.displayString(layout: layout)

        do {
            try hotKeySetting.change(to: hotKey)

            message = .info("ホットキーを \(name) にしました。")
            render()

            return true
        } catch {
            message = .warning(Self.reason(error, name: name))
            render()

            return false
        }
    }

    @objc private func resetToStandard() {
        recorder.stopRecording()

        _ = change(to: .standard)
    }

    private func render() {
        recorder.hotKey = hotKeySetting.hotKey
        resetButton.isEnabled = hotKeySetting.hotKey != .standard || !hotKeySetting.isActive

        var shown = message
        if case .none = message, !recorder.isRecording, !hotKeySetting.isActive {
            let name = hotKeySetting.hotKey.displayString(layout: layout)
            shown = .warning("今のホットキー（\(name)）は登録できていないので、効きません。他の組み合わせに変えてください。")
        }

        switch shown {
        case .none:
            messageLabel.stringValue = ""
        case .info(let text):
            messageLabel.stringValue = text
            messageLabel.textColor = .secondaryLabelColor
        case .warning(let text):
            messageLabel.stringValue = text
            messageLabel.textColor = .systemRed
        }
    }

    private static func reason(_ error: HotKeySetting.ChangeError, name: String) -> String {
        switch error {
        case .invalid(.noModifier):
            "修飾キー（⌘ ⌥ ⌃）を含む組み合わせにしてください。"

        case .invalid(.shiftOnly):
            "⇧ だけの組み合わせは、文字の入力と区別できないので使えません。⌘ ⌥ ⌃ のどれかを足してください。"

        case .usedBySystem:
            "\(name) は macOS のショートカットが使っています。「システム設定」の「キーボード」>"
                + "「キーボードショートカット」で外すと、使えるようになります。"

        case .notRegistered(let error as GlobalHotKey.RegistrationError)
        where error.isTakenByAnotherApp:
            "\(name) は他のアプリが使っているので、設定できません。"

        case .notRegistered(let error as GlobalHotKey.RegistrationError):
            "\(name) を登録できませんでした（エラー \(error.status)）。"

        case .notRegistered(let error):
            "\(name) を登録できませんでした（\(error.localizedDescription)）。"
        }
    }
}
