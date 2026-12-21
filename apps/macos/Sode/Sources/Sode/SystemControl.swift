import AppKit
import CoreAudio
import IOKit.pwr_mgt
import SodeCore

/// OS の操作を、OS に頼んで行う。
@MainActor
final class SystemControl {
    enum Failure: Error, CustomStringConvertible {
        /// OS が頼みを受けられなかった。値は OS が返したコード。
        case rejected(Int32)

        /// 再起動・シャットダウン・ログアウトを頼む許可が無い。
        case notPermitted

        /// 今の出力デバイスは、音を切れない。
        case cannotMute

        /// 画面をロックする仕組みが、この macOS に無い。
        case cannotLock

        var description: String {
            switch self {
            case .rejected(let code):
                "OS が受け付けませんでした（\(code)）。"
            case .notPermitted:
                "「システム設定」の「プライバシーとセキュリティ」>「オートメーション」で、sode の「loginwindow」をオンにしてください。"
            case .cannotMute:
                "今の出力デバイスは、音を切れません。"
            case .cannotLock:
                "この macOS では、画面をロックできません。"
            }
        }
    }

    /// `command` を行う。頼めたら戻る。行えないときは `Failure` を投げる。
    ///
    /// 再起動・シャットダウン・ログアウトは、OS の通常の手順で行う。保存していない書類があれば、そのアプリが
    /// 保存を尋ね、止めることもできる。戻った時点では、まだ終わっていない。
    func perform(_ command: SystemCommand) throws {
        switch command {
        case .sleep: try sleep()
        case .lockScreen: try lockScreen()
        case .logOut: try sendToLoginWindow(AEEventID(kAEReallyLogOut))
        case .restart: try sendToLoginWindow(AEEventID(kAERestart))
        case .shutDown: try sendToLoginWindow(AEEventID(kAEShutDown))
        case .toggleMute: try toggleMute()
        }
    }

    private func sleep() throws {
        // `pmset sleepnow` と同じ頼み方。ログインしているユーザーなら、管理者の権限は要らない。
        let connection = IOPMFindPowerManagement(kIOMainPortDefault)
        guard connection != IO_OBJECT_NULL else { throw Failure.rejected(KERN_FAILURE) }
        defer { IOServiceClose(connection) }

        let result = IOPMSleepSystem(connection)
        guard result == kIOReturnSuccess else { throw Failure.rejected(result) }
    }

    /// Apple が示している、再起動・シャットダウン・ログアウトの頼み方（Technical Q&A QA1134）。
    /// 確認の画面を出さずに、アプリに終了を頼むところから始まる。
    private func sendToLoginWindow(_ eventID: AEEventID) throws {
        let event = NSAppleEventDescriptor(
            eventClass: AEEventClass(kCoreEventClass), eventID: eventID,
            targetDescriptor: NSAppleEventDescriptor(bundleIdentifier: "com.apple.loginwindow"),
            returnID: AEReturnID(kAutoGenerateReturnID),
            transactionID: AETransactionID(kAnyTransactionID))

        do {
            _ = try event.sendEvent(options: [.noReply], timeout: TimeInterval(kAEDefaultTimeout))
        } catch let error as NSError where error.code == errAEEventNotPermitted {
            throw Failure.notPermitted
        } catch let error as NSError {
            throw Failure.rejected(Int32(error.code))
        }
    }

    private func lockScreen() throws {
        // 公開された API は無い。⌃⌘Q と同じ処理を、ログインの画面の仕組みから呼ぶ。
        typealias LockScreen = @convention(c) () -> Void

        guard
            let framework = dlopen(
                "/System/Library/PrivateFrameworks/login.framework/Versions/Current/login", RTLD_LAZY),
            let symbol = dlsym(framework, "SACLockScreenImmediate")
        else {
            throw Failure.cannotLock
        }

        unsafeBitCast(symbol, to: LockScreen.self)()
    }

    private func toggleMute() throws {
        let device = try defaultOutputDevice()

        var address = AudioObjectPropertyAddress(
            mSelector: kAudioDevicePropertyMute, mScope: kAudioDevicePropertyScopeOutput,
            mElement: kAudioObjectPropertyElementMain)

        var settable: DarwinBoolean = false
        guard AudioObjectHasProperty(device, &address),
            AudioObjectIsPropertySettable(device, &address, &settable) == noErr, settable.boolValue
        else {
            throw Failure.cannotMute
        }

        var muted: UInt32 = 0
        var size = UInt32(MemoryLayout<UInt32>.size)
        try check(AudioObjectGetPropertyData(device, &address, 0, nil, &size, &muted))

        var toggled: UInt32 = muted == 0 ? 1 : 0
        try check(AudioObjectSetPropertyData(device, &address, 0, nil, size, &toggled))
    }

    private func defaultOutputDevice() throws -> AudioDeviceID {
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)

        var device = AudioDeviceID(kAudioObjectUnknown)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        try check(
            AudioObjectGetPropertyData(
                AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device))
        guard device != kAudioObjectUnknown else { throw Failure.cannotMute }

        return device
    }

    private func check(_ status: OSStatus) throws {
        guard status == noErr else { throw Failure.rejected(status) }
    }
}
