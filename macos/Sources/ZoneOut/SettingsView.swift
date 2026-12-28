import ServiceManagement
import SwiftUI

/// The settings window, with the standard toolbar tabs of a Mac app.
@MainActor
func makeSettingsWindow(headset: Headset) -> NSWindow {
    let size = NSSize(width: 460, height: 290)
    let tabs = NSTabViewController()
    tabs.tabStyle = .toolbar

    func add(_ title: String, _ symbol: String, _ view: some View) {
        let controller = NSHostingController(rootView: view.frame(width: size.width, height: size.height))
        controller.preferredContentSize = size
        controller.title = title
        let item = NSTabViewItem(viewController: controller)
        item.label = title
        item.image = NSImage(systemSymbolName: symbol, accessibilityDescription: nil)
        tabs.addTabViewItem(item)
    }
    add("General", "gearshape", GeneralSettings())
    add("Headset", "headphones", HeadsetSettings(headset: headset))
    add("Notifications", "bell.badge", NotificationSettings())

    let window = NSWindow(contentViewController: tabs)
    window.styleMask = [.titled, .closable]
    window.toolbarStyle = .preference
    window.isReleasedWhenClosed = false
    window.setContentSize(size)
    window.center()
    return window
}

struct GeneralSettings: View {
    @State private var login = LoginItem()
    @AppStorage(Prefs.batteryInMenuBar) private var batteryInMenuBar = false

    var body: some View {
        Form {
            Section {
                Toggle(isOn: Binding(get: { login.isOn }, set: login.set)) {
                    Text("Open at login")
                    Text("ZoneOut starts in the menu bar when you log in to your Mac.")
                }
                if login.status == .requiresApproval {
                    LabeledContent {
                        Button("Open Login Items…") { SMAppService.openSystemSettingsLoginItems() }
                    } label: {
                        Label("Allow ZoneOut in System Settings to finish turning this on.",
                              systemImage: "exclamationmark.triangle")
                    }
                }
                if let error = login.error {
                    Label(error, systemImage: "exclamationmark.triangle").foregroundStyle(.red)
                }
            }
            Section {
                Toggle(isOn: $batteryInMenuBar) {
                    Text("Show battery in the menu bar")
                    Text("For earbuds, this is the bud with less charge.")
                }
            }
        }
        .formStyle(.grouped)
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            login.refresh()
        }
    }
}

struct HeadsetSettings: View {
    let headset: Headset

    var body: some View {
        if headset.link == .connected {
            Form {
                Section("Power") {
                    if let minutes = headset.state.autoOff {
                        Picker("Turn off when not in use", selection: choice(minutes, headset.setAutoOff)) {
                            ForEach(choices(including: minutes), id: \.self) {
                                Text($0 == 0 ? "Never" : "After \($0) minutes").tag($0)
                            }
                        }
                    }
                    if let startup = headset.state.startupNoise {
                        Picker("Noise control when turned on", selection: choice(startup, headset.setStartupNoise)) {
                            Text("Same as last time").tag(3)
                            Divider()
                            ForEach(NoiseMode.allCases, id: \.rawValue) { Text($0.title).tag($0.rawValue) }
                        }
                    }
                }
                Section("Voice guidance") {
                    if let on = headset.state.voiceGuide {
                        Toggle("Spoken messages and beeps", isOn: Binding(get: { on }, set: headset.setVoiceGuide))
                    }
                    if let language = headset.state.language {
                        Picker("Language", selection: choice(language, headset.setLanguage)) {
                            Text("English").tag(0)
                            Text("Japanese").tag(1)
                            Text("Chinese").tag(2)
                        }
                        .disabled(headset.state.voiceGuide == false)
                    }
                }
            }
            .formStyle(.grouped)
        } else {
            LinkMessage(link: headset.link)
                .frame(maxWidth: 320, maxHeight: .infinity)
        }
    }

    private func choice(_ value: Int, _ set: @escaping (Int) -> Void) -> Binding<Int> {
        Binding(get: { value }, set: set)
    }

    private func choices(including current: Int) -> [Int] {
        Set(headset.model.autoOffChoices + [current]).sorted()
    }
}

struct NotificationSettings: View {
    @AppStorage(Prefs.alertBattery) private var battery = false
    @AppStorage(Prefs.alertBatteryLevel) private var batteryLevel = 20
    @AppStorage(Prefs.alertMicrophone) private var microphone = false
    @AppStorage(Prefs.alertNoise) private var noise = false
    @State private var denied = false

    var body: some View {
        Form {
            Section {
                Toggle("Low battery", isOn: asking($battery))
                if battery {
                    Picker("Warn me at", selection: $batteryLevel) {
                        ForEach([10, 20, 30, 40, 50], id: \.self) { Text("\($0)%").tag($0) }
                    }
                }
            }
            Section {
                Toggle("Microphone muted or unmuted", isOn: asking($microphone))
                Toggle("Noise control changed on the headset", isOn: asking($noise))
            }
            if denied {
                Label("Notifications are off for ZoneOut. Turn them on in System Settings › Notifications.",
                      systemImage: "exclamationmark.triangle")
            }
        }
        .formStyle(.grouped)
    }

    /// Asks for permission when a notification is first turned on, not at launch.
    private func asking(_ value: Binding<Bool>) -> Binding<Bool> {
        Binding(get: { value.wrappedValue }, set: { on in
            value.wrappedValue = on
            if on { Task { denied = !(await Alerts.requestPermission()) } }
        })
    }
}
