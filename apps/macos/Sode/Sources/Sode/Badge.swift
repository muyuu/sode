import AppKit

/// 角の丸い地に載せた、短い語。
final class Badge: NSBox {
    enum Style {
        /// 今の状態を示す、目立つ色。
        case accent

        /// 打つ語を示す、控えめな色。
        case quiet
    }

    private let label = NSTextField(labelWithString: "")

    var text: String {
        get { label.stringValue }
        set { label.stringValue = newValue }
    }

    init(style: Style) {
        super.init(frame: .zero)

        boxType = .custom
        titlePosition = .noTitle
        borderWidth = 0
        cornerRadius = 5
        contentViewMargins = .zero

        switch style {
        case .accent:
            fillColor = .controlAccentColor
            label.textColor = .white
            label.font = .systemFont(ofSize: 12, weight: .medium)
        case .quiet:
            fillColor = .quaternaryLabelColor
            label.textColor = .labelColor
            label.font = .monospacedSystemFont(ofSize: 12, weight: .medium)
        }

        label.translatesAutoresizingMaskIntoConstraints = false
        addSubview(label)
        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 7),
            label.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -7),
            label.topAnchor.constraint(equalTo: topAnchor, constant: 3),
            label.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -3),
        ])
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }
}
