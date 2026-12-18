import IOKit.pwr_mgt
import SodeKit

/// OS の操作を、OS に頼んで行う。
@MainActor
final class SystemControl {
    struct Failure: Error {
        let code: kern_return_t
    }

    /// `command` を行う。頼めたら戻る。OS が頼みを受けられなかったときは `Failure` を投げる。
    func perform(_ command: SystemCommand) throws {
        switch command {
        case .sleep: try sleep()
        }
    }

    private func sleep() throws {
        // `pmset sleepnow` と同じ頼み方。ログインしているユーザーなら、管理者の権限は要らない。
        let connection = IOPMFindPowerManagement(kIOMainPortDefault)
        guard connection != IO_OBJECT_NULL else { throw Failure(code: KERN_FAILURE) }
        defer { IOServiceClose(connection) }

        let result = IOPMSleepSystem(connection)
        guard result == kIOReturnSuccess else { throw Failure(code: result) }
    }
}
