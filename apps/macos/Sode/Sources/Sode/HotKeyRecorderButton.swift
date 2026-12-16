import AppKit
import Carbon.HIToolbox
import SodeKit

/// ホットキーを入れる欄。押すと記録を始め、その間に押したキーの組み合わせを受け取る。
///
/// 記録は、組み合わせが受け入れられたとき、Esc、もう一度押したとき、フォーカスが他へ移ったとき、
/// ウインドウがキー入力を受けなくなったときに終わる。
@MainActor
final class HotKeyRecorderButton: NSButton {
    private let layout: any KeyboardLayout

    /// 記録していない間に見せる、今のホットキー。
    var hotKey: HotKey {
        didSet { updateTitle() }
    }

    private(set) var isRecording = false

    /// 記録を始めた後と、終えた後に呼ばれる。引数は、記録中か。
    var onRecordingChange: ((Bool) -> Void)?

    /// 記録中に組み合わせが押されるたびに呼ばれる。`true` を返すと、記録を終える。
    var onRecord: ((HotKey) -> Bool)?

    private var heldModifiers: HotKey.Modifiers = []
    private var resignKeyObserver: (any NSObjectProtocol)?

    init(hotKey: HotKey, layout: any KeyboardLayout) {
        self.hotKey = hotKey
        self.layout = layout

        super.init(frame: .zero)

        bezelStyle = .rounded
        setButtonType(.momentaryPushIn)
        target = self
        action = #selector(toggleRecording)
        setAccessibilityLabel("ランチャーを出すホットキー")

        updateTitle()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    // キーボードのフルアクセスが切の環境でも、押したらキー入力を受けられるようにする。
    override var acceptsFirstResponder: Bool { true }

    /// 記録をやめる。記録していないときは何も起きない。
    func stopRecording() {
        guard isRecording else { return }

        isRecording = false
        heldModifiers = []
        updateTitle()

        onRecordingChange?(false)
    }

    @objc private func toggleRecording() {
        if isRecording {
            stopRecording()
            return
        }

        guard window?.makeFirstResponder(self) == true else { return }

        isRecording = true
        heldModifiers = []
        updateTitle()

        onRecordingChange?(true)
    }

    private func updateTitle() {
        title =
            if !isRecording {
                hotKey.displayString(layout: layout)
            } else if heldModifiers.isEmpty {
                "キーを押す…"
            } else {
                heldModifiers.symbols + "…"
            }
    }

    private func record(_ event: NSEvent) {
        let modifiers = HotKey.Modifiers(event.modifierFlags)

        if event.keyCode == UInt16(kVK_Escape), modifiers.isEmpty {
            stopRecording()
            return
        }

        let pressed = HotKey(keyCode: event.keyCode, modifiers: modifiers)
        if onRecord?(pressed) == true {
            stopRecording()
        }
    }

    // ⌘W のようにメニューやボタンのキーと重なる組み合わせも、記録中は欄に入れる。
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        guard isRecording, event.type == .keyDown, window?.firstResponder === self else {
            return super.performKeyEquivalent(with: event)
        }

        record(event)

        return true
    }

    override func keyDown(with event: NSEvent) {
        guard isRecording else {
            super.keyDown(with: event)
            return
        }

        record(event)
    }

    override func flagsChanged(with event: NSEvent) {
        guard isRecording else {
            super.flagsChanged(with: event)
            return
        }

        heldModifiers = HotKey.Modifiers(event.modifierFlags)
        updateTitle()
    }

    override func resignFirstResponder() -> Bool {
        stopRecording()

        return super.resignFirstResponder()
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()

        if let resignKeyObserver {
            NotificationCenter.default.removeObserver(resignKeyObserver)
            self.resignKeyObserver = nil
        }
        guard let window else {
            stopRecording()
            return
        }

        // 記録したまま他のアプリに移ると、ホットキーが止まったままになる。
        resignKeyObserver = NotificationCenter.default.addObserver(
            forName: NSWindow.didResignKeyNotification, object: window, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.stopRecording() }
        }
    }
}
