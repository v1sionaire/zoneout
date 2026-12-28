import SwiftUI

@main
struct ZoneOutApp: App {
    @NSApplicationDelegateAdaptor private var delegate: AppDelegate
    @AppStorage(Prefs.batteryInMenuBar) private var batteryInMenuBar = false

    var body: some Scene {
        MenuBarExtra {
            PanelView(headset: delegate.headset, openSettings: delegate.showSettings)
        } label: {
            let headset = delegate.headset
            Image(systemName: headset.model.symbol)
                .accessibilityLabel("ZoneOut")
            if batteryInMenuBar, headset.link == .connected, let level = headset.state.lowestBattery {
                Text("\(level)%")
            }
        }
        .menuBarExtraStyle(.window)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let headset = Headset()
    private let alerts = Alerts()
    private var settingsWindow: NSWindow?

    func applicationDidFinishLaunching(_ notification: Notification) {
        headset.onChange = { [weak self] old, new in
            guard let self else { return }
            alerts.headsetChanged(from: old, to: new, name: headset.model.name)
        }
        headset.start()

        // A menu bar app is easy to miss the first time, so show a window once.
        if !UserDefaults.standard.bool(forKey: Prefs.hasLaunched) {
            UserDefaults.standard.set(true, forKey: Prefs.hasLaunched)
            showSettings()
        }
    }

    /// Opening the app again from Finder or Spotlight.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        showSettings()
        return false
    }

    func showSettings() {
        if settingsWindow == nil { settingsWindow = makeSettingsWindow(headset: headset) }
        NSApp.activate()
        settingsWindow?.makeKeyAndOrderFront(nil)
        settingsWindow?.orderFrontRegardless()
    }
}

enum Prefs {
    static let hasLaunched = "hasLaunched"
    static let batteryInMenuBar = "batteryInMenuBar"
    static let alertBattery = "alertBattery"
    static let alertBatteryLevel = "alertBatteryLevel"
    static let alertMicrophone = "alertMicrophone"
    static let alertNoise = "alertNoise"
}
