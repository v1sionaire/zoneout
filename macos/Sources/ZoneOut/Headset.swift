import Foundation
import Observation

/// The headset as the interface sees it: live values in, user changes out.
@MainActor @Observable
final class Headset {
    enum Link: Equatable { case noReceiver, wrongSwitch, connecting, notLinked, connected }

    private(set) var link: Link = .noReceiver
    private(set) var model: Model = .buds
    private(set) var state = HeadsetState()

    /// Called with (old, new) after a report from the headset changes something.
    @ObservationIgnored var onChange: (HeadsetState, HeadsetState) -> Void = { _, _ in }

    @ObservationIgnored private let receiver = Receiver()
    @ObservationIgnored private var polling: Task<Void, Never>?
    @ObservationIgnored private var lastReply = ContinuousClock.now
    @ObservationIgnored private var sequence: UInt8 = 1
    @ObservationIgnored private var heldUntil: [Field: ContinuousClock.Instant] = [:]
    @ObservationIgnored private var pending: [Field: (command: UInt8, params: [UInt8])] = [:]
    @ObservationIgnored private var flushing = false

    init() {}

    /// For previews and tests: a fixed state with no device behind it.
    init(link: Link, model: Model = .buds, state: HeadsetState = HeadsetState()) {
        self.link = link
        self.model = model
        self.state = state
    }

    func start() {
        receiver.onPresence = { [weak self] in self?.presenceChanged($0) }
        receiver.onReport = { [weak self] in self?.received($0) }
        receiver.start()
    }

    // MARK: Changes from the user

    func setVolume(_ value: Int) {
        state.volume = value
        write(.volume, Command.volume, [0, UInt8(value), 0xFF])
    }

    func setBalance(_ value: Int) {
        state.balance = value
        write(.balance, Command.balance, [UInt8(value)])
    }

    func setSidetone(_ value: Int) {
        state.sidetone = value
        write(.sidetone, Command.sidetone, [UInt8(value), 0xFF])
    }

    func setNoise(_ mode: NoiseMode) {
        state.noise = mode
        writeNoise()
    }

    func setAmbientLevel(_ value: Int) {
        state.ambientLevel = value
        writeNoise()
    }

    func setFocusOnVoice(_ on: Bool) {
        state.focusOnVoice = on
        writeNoise()
    }

    func setStartupNoise(_ value: Int) {
        state.startupNoise = value
        write(.startupNoise, Command.startupNoise, [UInt8(value)])
    }

    func setAutoOff(_ minutes: Int) {
        state.autoOff = minutes
        write(.autoOff, Command.autoOff, model == .buds ? [UInt8(minutes)] : [UInt8(minutes), 0x05])
    }

    func setLanguage(_ value: Int) {
        state.language = value
        write(.language, Command.language, [UInt8(value)])
    }

    func setVoiceGuide(_ on: Bool) {
        state.voiceGuide = on
        write(.voiceGuide, Command.voiceGuide, [on ? 1 : 0])
    }

    private func writeNoise() {
        write(.noise, Command.noise, [UInt8(state.noise.rawValue), UInt8(state.ambientLevel),
                                      0xFF, state.focusOnVoice ? 1 : 0])
    }

    /// Sends at most one packet every 60 ms, keeping only the newest value of
    /// each setting, so dragging a slider does not flood the headset.
    private func write(_ field: Field, _ command: UInt8, _ params: [UInt8]) {
        heldUntil[field] = .now + .seconds(1.5)
        pending[field] = (command, params)
        guard !flushing else { return }
        flushing = true
        Task {
            while let (field, next) = pending.first {
                pending[field] = nil
                receiver.send(Packet.write(next.command, next.params, sequence: sequence))
                sequence = sequence == 255 ? 1 : sequence + 1
                try? await Task.sleep(for: .milliseconds(60))
            }
            flushing = false
        }
    }

    // MARK: Reports from the headset

    private func presenceChanged(_ presence: Receiver.Presence) {
        switch presence {
        case .ready(let model):
            guard polling == nil else { return }
            self.model = model
            state = HeadsetState()
            link = .connecting
            polling = Task { [weak self] in await self?.poll() }
        case .absent, .wrongSwitch:
            polling?.cancel()
            polling = nil
            link = presence == .absent ? .noReceiver : .wrongSwitch
        }
    }

    /// The transceiver stays on USB when the headset is off but stops answering,
    /// so silence after two rounds of questions means the headset is gone.
    private func poll() async {
        var misses = 0
        while !Task.isCancelled {
            let asked = ContinuousClock.now
            for command in [Command.audioStatus, Command.noiseStatus, Command.systemStatus] {
                receiver.send(Packet.read(command))
                // The Buds take up to 300 ms to answer.
                try? await Task.sleep(for: .milliseconds(400))
                if Task.isCancelled { return }
            }
            if lastReply > asked {
                misses = 0
                try? await Task.sleep(for: .seconds(10))
            } else {
                misses += 1
                if misses >= 2 { link = .notLinked }
                try? await Task.sleep(for: .seconds(misses >= 2 ? 2 : 0.5))
            }
        }
    }

    private func received(_ report: [UInt8]) {
        let now = ContinuousClock.now
        let held = Set(heldUntil.filter { $0.value > now }.keys)
        var new = state
        guard new.apply(report, model: model, held: held) else { return }
        lastReply = now

        let old = state
        let wasConnected = link == .connected
        if new != old { state = new }
        // Connected only once real values are in, so controls never show defaults.
        if !wasConnected, report[9] == Command.systemStatus { link = .connected }
        if wasConnected, new != old { onChange(old, new) }
    }
}
