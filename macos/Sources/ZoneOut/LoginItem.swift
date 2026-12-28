import Observation
import ServiceManagement

/// "Open at login". macOS owns this setting, so it is read back rather than stored.
@MainActor @Observable
final class LoginItem {
    private(set) var status = SMAppService.mainApp.status
    private(set) var error: String?

    var isOn: Bool { status == .enabled || status == .requiresApproval }

    func refresh() { status = SMAppService.mainApp.status }

    func set(_ on: Bool) {
        error = nil
        do {
            if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
        } catch {
            self.error = error.localizedDescription
        }
        refresh()
        // macOS reports an error while approval is pending; the status says it better.
        if status == .requiresApproval { error = nil }
    }
}
