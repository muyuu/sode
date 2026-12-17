import AppKit
import ServiceManagement
import SodeKit

/// 設定のうち、ログイン時に起動するかを変えるところ。
@MainActor
final class LaunchAtLoginView: NSView {
    private let launchAtLogin: LaunchAtLogin

    private let checkbox = NSButton(
        checkboxWithTitle: "ログイン時に起動する", target: nil, action: nil)
    private let openLoginItemsButton = NSButton(
        title: "ログイン項目を開く…", target: nil, action: nil)
    private let messageLabel = NSTextField(wrappingLabelWithString: "")

    /// 変えられなかった理由。
    private var failure: String?

    init(launchAtLogin: LaunchAtLogin) {
        self.launchAtLogin = launchAtLogin

        super.init(frame: .zero)

        setUpContent()
        render()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    override func viewWillMove(toWindow newWindow: NSWindow?) {
        super.viewWillMove(toWindow: newWindow)

        let name = NSWindow.didBecomeKeyNotification
        NotificationCenter.default.removeObserver(self, name: name, object: nil)

        // システム設定で変えられても、macOS は知らせてこない。
        // システム設定から戻ってくると、このウインドウがまた前面になる。
        if let newWindow {
            NotificationCenter.default.addObserver(
                self, selector: #selector(windowDidBecomeKey), name: name, object: newWindow)
        }
    }

    private func setUpContent() {
        checkbox.target = self
        checkbox.action = #selector(toggle)

        openLoginItemsButton.bezelStyle = .rounded
        openLoginItemsButton.target = self
        openLoginItemsButton.action = #selector(openLoginItems)

        let row = NSStackView(views: [checkbox, openLoginItemsButton])
        row.orientation = .horizontal
        row.alignment = .firstBaseline
        row.spacing = 8

        // ボタンとメッセージが出たり消えたりしても、ウインドウの大きさを変えない。
        row.detachesHiddenViews = false
        messageLabel.heightAnchor.constraint(greaterThanOrEqualToConstant: 30).isActive = true

        messageLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        messageLabel.textColor = .systemRed

        let column = NSStackView(views: [row, messageLabel])
        column.orientation = .vertical
        column.alignment = .leading
        column.spacing = 10
        column.translatesAutoresizingMaskIntoConstraints = false
        addSubview(column)

        NSLayoutConstraint.activate([
            column.topAnchor.constraint(equalTo: topAnchor),
            column.leadingAnchor.constraint(equalTo: leadingAnchor),
            column.trailingAnchor.constraint(equalTo: trailingAnchor),
            column.bottomAnchor.constraint(equalTo: bottomAnchor),
            messageLabel.widthAnchor.constraint(equalTo: column.widthAnchor),
        ])
    }

    @objc private func windowDidBecomeKey() {
        failure = nil
        render()
    }

    @objc private func toggle() {
        let isOn = checkbox.state == .on

        do {
            try launchAtLogin.change(to: isOn)
            failure = nil
        } catch {
            let action = isOn ? "オン" : "オフ"
            failure = "\(action)にできませんでした（\(error.localizedDescription)）。"
        }

        render()
    }

    @objc private func openLoginItems() {
        SMAppService.openSystemSettingsLoginItems()
    }

    private func render() {
        let status = launchAtLogin.status

        checkbox.state = status == .enabled ? .on : .off
        openLoginItemsButton.isHidden = status != .requiresApproval

        if let failure {
            messageLabel.stringValue = failure
        } else if status == .requiresApproval {
            messageLabel.stringValue =
                "macOS で許可されていないので、ログイン時に起動しません。"
                + "「ログイン項目を開く…」を押して、一覧の sode をオンにしてください。"
        } else {
            messageLabel.stringValue = ""
        }
    }
}

/// `SMAppService` での、このアプリのログイン項目。
struct MainAppLoginItem: LoginItem {
    var status: LoginItemStatus {
        switch SMAppService.mainApp.status {
        case .enabled: .enabled
        case .requiresApproval: .requiresApproval

        // 一度も登録していないアプリは、`notRegistered` ではなく `notFound` になることがある。
        case .notRegistered, .notFound: .notRegistered
        @unknown default: .notRegistered
        }
    }

    func register() throws {
        try SMAppService.mainApp.register()
    }

    func unregister() throws {
        try SMAppService.mainApp.unregister()
    }
}
