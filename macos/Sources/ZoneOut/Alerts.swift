import UserNotifications

/// Posts the notifications chosen in Settings.
@MainActor
final class Alerts {
    private var warnedAboutBattery = false

    func headsetChanged(from old: HeadsetState, to new: HeadsetState, name: String) {
        let prefs = UserDefaults.standard

        if let level = new.lowestBattery {
            let threshold = prefs.object(forKey: Prefs.alertBatteryLevel) as? Int ?? 20
            if level > threshold {
                warnedAboutBattery = false
            } else if !warnedAboutBattery, !new.charging, prefs.bool(forKey: Prefs.alertBattery) {
                warnedAboutBattery = true
                post("\(name) battery is low", "\(level)% remaining")
            }
        }
        if old.micMuted != new.micMuted, prefs.bool(forKey: Prefs.alertMicrophone) {
            post(name, new.micMuted ? "Microphone muted" : "Microphone on")
        }
        if old.noise != new.noise, prefs.bool(forKey: Prefs.alertNoise) {
            post(name, "Noise control: \(new.noise.title)")
        }
    }

    /// Returns whether the user allows notifications, asking them the first time.
    static func requestPermission() async -> Bool {
        (try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound])) ?? false
    }

    private func post(_ title: String, _ body: String) {
        let content = UNMutableNotificationContent()
        content.title = title
        content.body = body
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil))
    }
}
