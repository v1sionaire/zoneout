import SwiftUI

/// The panel under the menu bar icon.
struct PanelView: View {
    let headset: Headset
    let openSettings: () -> Void

    var body: some View {
        VStack(spacing: 14) {
            header
            if headset.link == .connected {
                NoiseSection(headset: headset)
                SoundSection(headset: headset)
            } else {
                LinkMessage(link: headset.link)
            }
            footer
        }
        .padding(14)
        .frame(width: 320)
    }

    private var header: some View {
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 1) {
                Text(headset.link == .noReceiver ? "ZoneOut" : headset.model.name)
                    .font(.headline)
                if headset.link == .connected {
                    Label(micText, systemImage: headset.state.micMuted ? "mic.slash.fill" : "mic.fill")
                        .font(.caption)
                        .foregroundStyle(headset.state.micMuted ? AnyShapeStyle(.orange) : AnyShapeStyle(.secondary))
                        .labelStyle(TightLabel())
                }
            }
            Spacer(minLength: 0)
            if headset.link == .connected { BatteryRow(state: headset.state) }
        }
    }

    private var micText: String {
        if !headset.state.micAttached { return "Microphone detached" }
        return headset.state.micMuted ? "Microphone muted" : "Microphone on"
    }

    private var footer: some View {
        HStack {
            // The panel closes by itself when the settings window takes focus.
            Button("Settings…", action: openSettings)
            .keyboardShortcut(",")
            Spacer()
            Button("Quit") { NSApp.terminate(nil) }
                .keyboardShortcut("q")
        }
        .buttonStyle(.borderless)
        .foregroundStyle(.secondary)
        .font(.callout)
    }
}

private struct TightLabel: LabelStyle {
    func makeBody(configuration: Configuration) -> some View {
        HStack(spacing: 4) { configuration.icon; configuration.title }
    }
}

// MARK: Battery

private struct BatteryRow: View {
    let state: HeadsetState

    var body: some View {
        HStack(spacing: 10) {
            if let level = state.battery {
                BatteryRing(level: level, name: "Headset", charging: state.charging) {
                    Image(systemName: state.charging ? "bolt.fill" : "headphones")
                }
            } else {
                BatteryRing(level: state.batteryLeft, name: "Left bud") { Text("L") }
                BatteryRing(level: state.batteryRight, name: "Right bud") { Text("R") }
                BatteryRing(level: state.batteryCase, name: "Case") {
                    Image(systemName: "earbuds.case.fill")
                }
            }
        }
    }
}

private struct BatteryRing<Icon: View>: View {
    let level: Int?
    let name: String
    var charging = false
    @ViewBuilder let icon: Icon

    private var color: Color {
        guard let level else { return .secondary }
        return level <= 10 ? .red : level <= 20 ? .orange : .green
    }

    var body: some View {
        VStack(spacing: 3) {
            ZStack {
                Circle().stroke(.quaternary, lineWidth: 3)
                Circle()
                    .trim(from: 0, to: Double(level ?? 0) / 100)
                    .stroke(color, style: StrokeStyle(lineWidth: 3, lineCap: .round))
                    .rotationEffect(.degrees(-90))
                icon.font(.system(size: 10, weight: .semibold))
                    .foregroundStyle(level == nil ? .tertiary : .primary)
            }
            .frame(width: 28, height: 28)
            Text(level.map { "\($0)%" } ?? "–")
                .font(.caption2.monospacedDigit())
                .foregroundStyle(.secondary)
        }
        .frame(minWidth: 32)
        .help(level == nil ? "\(name): not connected" : "\(name): \(level!)%")
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(name) battery")
        .accessibilityValue(level.map { "\($0) percent\(charging ? ", charging" : "")" } ?? "Not connected")
    }
}

// MARK: Controls

private struct Card<Content: View>: View {
    @ViewBuilder let content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 12) { content }
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(.quaternary.opacity(0.5), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}

private struct NoiseSection: View {
    let headset: Headset

    var body: some View {
        Card {
            HStack(alignment: .top, spacing: 0) {
                button(.cancelling, "Noise\nCancelling", "person.crop.circle.fill")
                button(.off, "Off", "person.fill")
                button(.ambient, "Ambient\nSound", "person.wave.2.fill")
            }
            if headset.state.noise == .ambient {
                Divider()
                LevelSlider(title: "Ambient level", value: headset.state.ambientLevel, range: 1...20,
                            low: "speaker.wave.1", high: "speaker.wave.3", set: headset.setAmbientLevel)
                Toggle(isOn: Binding(get: { headset.state.focusOnVoice }, set: headset.setFocusOnVoice)) {
                    Text("Focus on voices").frame(maxWidth: .infinity, alignment: .leading)
                }
                .toggleStyle(.switch)
                .controlSize(.small)
            }
        }
    }

    private func button(_ mode: NoiseMode, _ title: String, _ symbol: String) -> some View {
        let selected = headset.state.noise == mode
        return Button { headset.setNoise(mode) } label: {
            VStack(spacing: 6) {
                Image(systemName: symbol)
                    .font(.system(size: 16, weight: .medium))
                    .foregroundStyle(selected ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
                    .frame(width: 40, height: 40)
                    .background(selected ? AnyShapeStyle(Color.accentColor) : AnyShapeStyle(.quaternary), in: Circle())
                Text(title)
                    .font(.caption)
                    .multilineTextAlignment(.center)
                    .foregroundStyle(selected ? .primary : .secondary)
            }
            .frame(maxWidth: .infinity)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(mode.title)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

private struct SoundSection: View {
    let headset: Headset

    private var balanceText: String {
        let chat = headset.state.balance
        return chat == 50 ? "Even" : chat < 50 ? "Game +\((50 - chat) * 2)%" : "Chat +\((chat - 50) * 2)%"
    }

    var body: some View {
        Card {
            LevelSlider(title: "Volume", value: headset.state.volume, range: 0...30,
                        low: "speaker.fill", high: "speaker.wave.3.fill", set: headset.setVolume)
            LevelSlider(title: "Game / chat balance", value: headset.state.balance, range: 0...100, step: 10,
                        text: balanceText, low: "gamecontroller.fill", high: "bubble.left.and.bubble.right.fill",
                        set: headset.setBalance)
            LevelSlider(title: "Hear your own voice", value: headset.state.sidetone, range: 0...10,
                        text: headset.state.sidetone == 0 ? "Off" : nil,
                        low: "mic", high: "mic.and.signal.meter", set: headset.setSidetone)
        }
    }
}

private struct LevelSlider: View {
    let title: String
    let value: Int
    let range: ClosedRange<Int>
    var step = 1
    var text: String?
    let low: String
    let high: String
    let set: (Int) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Text(title)
                Spacer()
                Text(text ?? "\(value)").monospacedDigit().foregroundStyle(.secondary)
            }
            .font(.callout)
            HStack(spacing: 6) {
                Image(systemName: low).frame(width: 20)
                Slider(value: Binding(
                    get: { Double(value) },
                    set: { new in
                        // Rounded here because a stepped Slider draws tick marks.
                        let rounded = Int((new / Double(step)).rounded()) * step
                        if rounded != value { set(rounded) }
                    }
                ), in: Double(range.lowerBound)...Double(range.upperBound))
                .controlSize(.small)
                .accessibilityLabel(title)
                .accessibilityValue(text ?? "\(value)")
                Image(systemName: high).frame(width: 20)
            }
            .font(.caption)
            .foregroundStyle(.secondary)
        }
    }
}

// MARK: Not connected

struct LinkMessage: View {
    let link: Headset.Link

    private var content: (symbol: String, title: String, detail: String) {
        switch link {
        case .noReceiver:
            ("cable.connector", "No transceiver found", "Plug in the USB transceiver that came with your headset.")
        case .wrongSwitch:
            ("switch.2", "Switch the transceiver to PC",
             "It is set to PS5/MOBILE, which plays sound but can’t be controlled. Move the slide switch on it to PC.")
        case .notLinked:
            ("earbuds.case", "Headset not connected", "Take the buds out of the case, or turn the headset on.")
        case .connecting, .connected:
            ("antenna.radiowaves.left.and.right", "Connecting…", "Reading the headset’s settings.")
        }
    }

    var body: some View {
        VStack(spacing: 6) {
            Image(systemName: content.symbol)
                .font(.system(size: 28))
                .foregroundStyle(.secondary)
                .frame(height: 36)
            Text(content.title).font(.headline)
            Text(content.detail)
                .font(.callout)
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(.vertical, 14)
        .padding(.horizontal, 8)
        .frame(maxWidth: .infinity)
    }
}
