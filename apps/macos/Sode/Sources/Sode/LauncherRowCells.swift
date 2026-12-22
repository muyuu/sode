import AppKit
import SodeCore
import SodeKit

/// 一覧の 1 行の中身。行の種類ごとに作る。
class RowCellView: NSTableCellView {
    class var reuseIdentifier: NSUserInterfaceItemIdentifier {
        NSUserInterfaceItemIdentifier(String(describing: self))
    }

    required init() {
        super.init(frame: .zero)
        identifier = Self.reuseIdentifier
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    override var backgroundStyle: NSView.BackgroundStyle {
        didSet { updateColors() }
    }

    var isSelected: Bool { backgroundStyle == .emphasized }

    /// 選ばれているかどうかに、文字の色を合わせる。
    func updateColors() {}
}

/// 行を確定する数字のキー。行の左端に、どの種類の行でも同じ幅で出す。
final class RowKeyCellView: RowCellView {
    static let width: CGFloat = 24

    private let box = NSBox()
    private let label = NSTextField(labelWithString: "")

    required init() {
        super.init()

        box.boxType = .custom
        box.titlePosition = .noTitle
        box.borderWidth = 0
        box.cornerRadius = 4
        box.contentViewMargins = .zero

        label.font = .monospacedDigitSystemFont(ofSize: 11, weight: .semibold)

        for view in [box, label] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            box.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            box.centerYAnchor.constraint(equalTo: centerYAnchor),
            box.widthAnchor.constraint(equalToConstant: 16),
            box.heightAnchor.constraint(equalToConstant: 16),

            label.centerXAnchor.constraint(equalTo: box.centerXAnchor),
            label.centerYAnchor.constraint(equalTo: box.centerYAnchor),
        ])
    }

    /// `key` が `nil` の行では、幅だけを空ける。
    func show(_ key: String?) {
        label.stringValue = key ?? ""
        box.isHidden = key == nil

        updateColors()
    }

    // 数字を、背景の色で抜く。
    override func updateColors() {
        box.fillColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
        label.textColor = isSelected ? .selectedContentBackgroundColor : .windowBackgroundColor
    }
}

/// 打って確定すると他の状態に入る語と、その状態の名前。
final class KeywordCellView: RowCellView {
    private let wordBadge = Badge(style: .quiet)
    private let titleLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        titleLabel.font = .systemFont(ofSize: 13)
        titleLabel.lineBreakMode = .byTruncatingTail
        titleLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        wordBadge.setContentHuggingPriority(.required, for: .horizontal)

        for view in [wordBadge, titleLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            wordBadge.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            wordBadge.centerYAnchor.constraint(equalTo: centerYAnchor),

            titleLabel.leadingAnchor.constraint(equalTo: wordBadge.trailingAnchor, constant: 8),
            titleLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            titleLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ keyword: LauncherKeyword, title: String) {
        wordBadge.text = keyword.word
        titleLabel.stringValue = title

        updateColors()
    }

    override func updateColors() {
        titleLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
    }
}

/// プラグインの候補の、アイコンと名前。種類を見分ける文字を添えることがある。
final class ItemCellView: RowCellView {
    private let iconView = NSImageView()
    private let nameLabel = NSTextField(labelWithString: "")
    private let detailLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        iconView.imageScaling = .scaleProportionallyUpOrDown

        nameLabel.font = .systemFont(ofSize: 13)
        nameLabel.lineBreakMode = .byTruncatingTail
        nameLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        detailLabel.font = .systemFont(ofSize: 11)
        detailLabel.setContentHuggingPriority(.required, for: .horizontal)
        detailLabel.setContentCompressionResistancePriority(.required, for: .horizontal)

        for view in [iconView, nameLabel, detailLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            iconView.widthAnchor.constraint(equalToConstant: 22),
            iconView.heightAnchor.constraint(equalToConstant: 22),

            nameLabel.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 8),
            nameLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            detailLabel.leadingAnchor.constraint(
                greaterThanOrEqualTo: nameLabel.trailingAnchor, constant: 8),
            detailLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            detailLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ item: LauncherItem) {
        let icon =
            switch item.icon {
            case .file(let path): NSWorkspace.shared.icon(forFile: path)
            case .folder(let path): Self.icon(ofFolder: path)
            case .symbol(let name): NSImage(systemSymbolName: name, accessibilityDescription: nil)
            }
        iconView.image = icon
        nameLabel.stringValue = item.name
        detailLabel.stringValue = item.detail ?? ""
        detailLabel.isHidden = item.detail == nil

        updateColors()
    }

    /// 無いフォルダでは、Finder の一般的なフォルダのアイコンにする。
    private static func icon(ofFolder path: String) -> NSImage? {
        FileManager.default.fileExists(atPath: path)
            ? NSWorkspace.shared.icon(forFile: path)
            : NSImage(named: NSImage.folderName)
    }

    override func updateColors() {
        let color: NSColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
        nameLabel.textColor = color
        detailLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
        // ファイルのアイコンは色を持つので変わらない。記号のアイコンだけが、文字と同じ色になる。
        iconView.contentTintColor = color
    }
}

/// 式と、その結果か、結果を出せない理由。
final class CalculationCellView: RowCellView {
    private let iconView = NSImageView()
    private let expressionLabel = NSTextField(labelWithString: "")
    private let resultLabel = NSTextField(labelWithString: "")

    private var isFailure = false

    required init() {
        super.init()

        iconView.image = NSImage(
            systemSymbolName: "plus.forwardslash.minus", accessibilityDescription: "計算")
        iconView.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 15, weight: .regular)

        expressionLabel.font = .systemFont(ofSize: 13)
        expressionLabel.lineBreakMode = .byTruncatingMiddle
        expressionLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        // 幅が足りないときは、式を省いて、結果を残す。
        resultLabel.setContentCompressionResistancePriority(.required, for: .horizontal)
        resultLabel.setContentHuggingPriority(.required, for: .horizontal)

        for view in [iconView, expressionLabel, resultLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            iconView.widthAnchor.constraint(equalToConstant: 22),
            iconView.heightAnchor.constraint(equalToConstant: 22),

            expressionLabel.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 8),
            expressionLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            resultLabel.leadingAnchor.constraint(
                equalTo: expressionLabel.trailingAnchor, constant: 6),
            resultLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            resultLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(expression: String, result: Calculation) {
        isFailure = false
        expressionLabel.stringValue = expression.trimmingCharacters(in: .whitespaces)

        resultLabel.font = .monospacedDigitSystemFont(ofSize: 13, weight: .semibold)
        resultLabel.stringValue = "\(result.isRounded ? "≈" : "=") \(result.display)"

        updateColors()
    }

    func show(expression: String, failure: String) {
        isFailure = true
        expressionLabel.stringValue = expression.trimmingCharacters(in: .whitespaces)

        resultLabel.font = .systemFont(ofSize: 13)
        resultLabel.stringValue = failure

        updateColors()
    }

    override func updateColors() {
        let quiet: NSColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor

        iconView.contentTintColor = quiet
        expressionLabel.textColor = quiet
        resultLabel.textColor =
            if isSelected {
                .alternateSelectedControlTextColor
            } else if isFailure {
                .secondaryLabelColor
            } else {
                .labelColor
            }
    }
}

/// スニペットの名前と、本文の先頭。複数行の本文には行数を添える。
final class SnippetCellView: RowCellView {
    private let nameLabel = NSTextField(labelWithString: "")
    private let bodyLabel = NSTextField(labelWithString: "")
    private let lineCountLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        nameLabel.font = .systemFont(ofSize: 13, weight: .medium)
        nameLabel.lineBreakMode = .byTruncatingTail
        nameLabel.setContentHuggingPriority(.required, for: .horizontal)

        bodyLabel.font = .systemFont(ofSize: 13)
        bodyLabel.lineBreakMode = .byTruncatingTail
        bodyLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        lineCountLabel.font = .systemFont(ofSize: 11)
        lineCountLabel.setContentHuggingPriority(.required, for: .horizontal)
        lineCountLabel.setContentCompressionResistancePriority(.required, for: .horizontal)

        for view in [nameLabel, bodyLabel, lineCountLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            nameLabel.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            nameLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
            // 長い名前が、本文の先頭を押し出さないようにする。
            nameLabel.widthAnchor.constraint(lessThanOrEqualTo: widthAnchor, multiplier: 0.45),

            bodyLabel.leadingAnchor.constraint(equalTo: nameLabel.trailingAnchor, constant: 10),
            bodyLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            lineCountLabel.leadingAnchor.constraint(equalTo: bodyLabel.trailingAnchor, constant: 8),
            lineCountLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            lineCountLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(name: String, body: EntrySummary) {
        nameLabel.stringValue = name
        bodyLabel.stringValue = body.line.isEmpty ? "（空白だけ）" : body.line
        lineCountLabel.stringValue = body.lineCount > 1 ? "\(body.lineCount) 行" : ""

        updateColors()
    }

    /// スニペットの代わりに並べる行を、同じ並びで見せる。
    func show(message: String, detail: String) {
        nameLabel.stringValue = message
        bodyLabel.stringValue = detail
        lineCountLabel.stringValue = ""

        updateColors()
    }

    override func updateColors() {
        nameLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor

        let quiet: NSColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
        bodyLabel.textColor = quiet
        lineCountLabel.textColor = quiet
    }
}

/// 履歴のテキストの項目を 1 行で見せる。複数行のテキストには行数を添える。
final class EntryCellView: RowCellView {
    private let lineLabel = NSTextField(labelWithString: "")
    private let lineCountLabel = NSTextField(labelWithString: "")

    private var isBlank = false

    required init() {
        super.init()

        lineLabel.lineBreakMode = .byTruncatingTail
        lineLabel.font = .systemFont(ofSize: 13)
        lineLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        lineCountLabel.font = .systemFont(ofSize: 11)
        lineCountLabel.setContentHuggingPriority(.required, for: .horizontal)

        for view in [lineLabel, lineCountLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            lineLabel.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            lineLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            lineCountLabel.leadingAnchor.constraint(equalTo: lineLabel.trailingAnchor, constant: 8),
            lineCountLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            lineCountLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ summary: EntrySummary) {
        isBlank = summary.line.isEmpty
        lineLabel.stringValue = isBlank ? "（空白だけ）" : summary.line

        lineCountLabel.stringValue = summary.lineCount > 1 ? "\(summary.lineCount) 行" : ""

        updateColors()
    }

    override func updateColors() {
        lineLabel.textColor =
            if isSelected {
                .alternateSelectedControlTextColor
            } else if isBlank {
                .secondaryLabelColor
            } else {
                .labelColor
            }
        lineCountLabel.textColor =
            isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
    }
}

/// 履歴の画像の項目の、縮小した画像と大きさ。
final class ImageCellView: RowCellView {
    static let height: CGFloat = 44

    private static let thumbnailSize = NSSize(width: 72, height: 36)

    /// 縮小した画像に要るピクセル数。どのディスプレイに出しても足りるように、Retina に合わせる。
    static let thumbnailPixels = CGSize(
        width: thumbnailSize.width * thumbnailScale, height: thumbnailSize.height * thumbnailScale)

    private static let thumbnailScale: CGFloat = 2

    private(set) var entryID: EntryId?

    private let frameBox = NSBox()
    private let thumbnailView = NSImageView()
    private let sizeLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        // 白い画像や透明な画像でも、どこまでが画像の場所かが分かるようにする。
        frameBox.boxType = .custom
        frameBox.titlePosition = .noTitle
        frameBox.borderWidth = 0
        frameBox.cornerRadius = 4
        frameBox.contentViewMargins = .zero
        frameBox.fillColor = .quaternaryLabelColor

        thumbnailView.imageScaling = .scaleProportionallyDown
        thumbnailView.contentTintColor = .secondaryLabelColor

        sizeLabel.font = .monospacedDigitSystemFont(ofSize: 13, weight: .regular)

        for view in [frameBox, thumbnailView, sizeLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            frameBox.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            frameBox.centerYAnchor.constraint(equalTo: centerYAnchor),
            frameBox.widthAnchor.constraint(equalToConstant: Self.thumbnailSize.width),
            frameBox.heightAnchor.constraint(equalToConstant: Self.thumbnailSize.height),

            thumbnailView.leadingAnchor.constraint(equalTo: frameBox.leadingAnchor),
            thumbnailView.trailingAnchor.constraint(equalTo: frameBox.trailingAnchor),
            thumbnailView.topAnchor.constraint(equalTo: frameBox.topAnchor),
            thumbnailView.bottomAnchor.constraint(equalTo: frameBox.bottomAnchor),

            sizeLabel.leadingAnchor.constraint(equalTo: frameBox.trailingAnchor, constant: 10),
            sizeLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            sizeLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    /// `thumbnail` は、まだ読めていないときに `nil` を渡す。読めたら `showThumbnail(_:)` で見せる。
    func show(_ id: EntryId, width: UInt32, height: UInt32, thumbnail: CGImage?) {
        entryID = id
        sizeLabel.stringValue = "\(width)×\(height)"

        showThumbnail(thumbnail)
        updateColors()
    }

    func showThumbnail(_ thumbnail: CGImage?) {
        thumbnailView.image =
            if let thumbnail {
                NSImage(
                    cgImage: thumbnail,
                    size: NSSize(
                        width: CGFloat(thumbnail.width) / Self.thumbnailScale,
                        height: CGFloat(thumbnail.height) / Self.thumbnailScale))
            } else {
                NSImage(systemSymbolName: "photo", accessibilityDescription: "画像")
            }
    }

    override func updateColors() {
        sizeLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
    }
}

/// 履歴のファイルの項目の、ファイルの名前。複数のときは件数を添える。
final class FilesCellView: RowCellView {
    private let iconView = NSImageView()
    private let namesLabel = NSTextField(labelWithString: "")
    private let countLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        iconView.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 14, weight: .regular)

        namesLabel.font = .systemFont(ofSize: 13)
        namesLabel.lineBreakMode = .byTruncatingTail
        namesLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        countLabel.font = .systemFont(ofSize: 11)
        countLabel.setContentHuggingPriority(.required, for: .horizontal)
        countLabel.setContentCompressionResistancePriority(.required, for: .horizontal)

        for view in [iconView, namesLabel, countLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            iconView.widthAnchor.constraint(equalToConstant: 22),
            iconView.heightAnchor.constraint(equalToConstant: 22),

            namesLabel.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 6),
            namesLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            countLabel.leadingAnchor.constraint(equalTo: namesLabel.trailingAnchor, constant: 8),
            countLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            countLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ summary: FilesSummary) {
        let hasMany = summary.count > 1

        iconView.image = NSImage(
            systemSymbolName: hasMany ? "doc.on.doc" : "doc", accessibilityDescription: "ファイル")
        namesLabel.stringValue = summary.line
        countLabel.stringValue = hasMany ? "\(summary.count) 件" : ""

        updateColors()
    }

    override func updateColors() {
        let quiet: NSColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor

        iconView.contentTintColor = quiet
        namesLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
        countLabel.textColor = quiet
    }
}
