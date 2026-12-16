import AppKit

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate

// Info.plist の LSUIElement と同じ指定。.app にまとめずに実行しても Dock に出さない。
app.setActivationPolicy(.accessory)

app.run()
