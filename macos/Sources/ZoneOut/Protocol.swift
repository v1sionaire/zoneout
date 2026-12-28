import Foundation

// The INZONE HID protocol. See SPECS.md at the top of the repository.

enum Model: Equatable {
    case buds, h9ii

    static let vendorID = 0x054c
    static let budsProductID = 0x0ec2
    static let h9iiProductID = 0x0fa8
    /// The Buds transceiver with its switch on PS5/MOBILE: audio only, no control.
    static let budsMobileProductID = 0x0ec3

    init?(productID: Int) {
        switch productID {
        case Self.budsProductID: self = .buds
        case Self.h9iiProductID: self = .h9ii
        default: return nil
        }
    }

    var name: String { self == .buds ? "INZONE Buds" : "INZONE H9 II" }
    var symbol: String { self == .buds ? "earbuds" : "headphones" }
    var autoOffChoices: [Int] { self == .buds ? [0, 15] : [0, 5, 10, 30, 60, 180] }
}

enum NoiseMode: Int, CaseIterable {
    case off = 0, cancelling = 1, ambient = 2

    var title: String {
        switch self {
        case .off: "Off"
        case .cancelling: "Noise Cancelling"
        case .ambient: "Ambient Sound"
        }
    }
}

enum Command {
    static let battery: UInt8 = 0x04
    static let audioStatus: UInt8 = 0x06
    static let noiseStatus: UInt8 = 0x07
    static let systemStatus: UInt8 = 0x08
    static let volume: UInt8 = 0x21
    static let balance: UInt8 = 0x22
    static let sidetone: UInt8 = 0x23
    static let microphone: UInt8 = 0x24
    static let noise: UInt8 = 0x41
    static let startupNoise: UInt8 = 0x43
    static let autoOff: UInt8 = 0x81
    static let language: UInt8 = 0x83
    static let voiceGuide: UInt8 = 0x84
    static let micAttached: UInt8 = 0x8F
}

enum Packet {
    static let size = 64
    static let reportID: UInt8 = 0x02

    static func read(_ command: UInt8) -> [UInt8] {
        build(command, mode: 0x01, sequence: 1, params: [])
    }

    static func write(_ command: UInt8, _ params: [UInt8], sequence: UInt8) -> [UInt8] {
        build(command, mode: 0x02, sequence: sequence, params: params)
    }

    private static func build(_ command: UInt8, mode: UInt8, sequence: UInt8, params: [UInt8]) -> [UInt8] {
        let type = UInt8(0x0C + params.count)
        var bytes: [UInt8] = [reportID, type, 0x01, 0x00, 0xFC, type - 4,
                              0x96, 0xC3, 0x41, command, mode, sequence, 0x00]
        bytes += params
        // The checksum covers everything from the magic bytes onwards.
        bytes.append(bytes[6...].reduce(0, &+))
        return bytes + [UInt8](repeating: 0, count: size - bytes.count)
    }
}

/// A setting the user can change.
enum Field: Hashable {
    case volume, balance, sidetone, noise, startupNoise, autoOff, language, voiceGuide
}

/// Everything the headset has told us. `nil` means not reported.
struct HeadsetState: Equatable {
    var batteryLeft: Int?
    var batteryRight: Int?
    var batteryCase: Int?
    var battery: Int?
    var charging = false

    var volume = 0
    var balance = 50
    var sidetone = 0

    var noise: NoiseMode = .off
    var ambientLevel = 20
    var focusOnVoice = false

    var micMuted = false
    var micAttached = true

    var startupNoise: Int?
    var autoOff: Int?
    var language: Int?
    var voiceGuide: Bool?

    /// The level worth warning about: the emptier bud, or the headset.
    var lowestBattery: Int? { [batteryLeft, batteryRight, battery].compactMap { $0 }.min() }

    /// Applies one incoming report. Fields in `held` keep their local value, so
    /// a slider being dragged is not pulled back by an older reply.
    /// Returns false if the report did not come from the headset.
    @discardableResult
    mutating func apply(_ d: [UInt8], model: Model, held: Set<Field> = []) -> Bool {
        // Category 0x14 is the headset; the transceiver answers for itself as 0x12.
        guard d.count >= 32, d[0] == Packet.reportID, d[2] == 0x04, d[8] == 0x14 else { return false }
        // 0x10 answers a read and 0xA0 is an event. Write acknowledgements carry no values.
        guard d[10] == 0x10 || d[10] == 0xA0 else { return true }

        func level(_ i: Int) -> Int? { d[i] <= 100 ? Int(d[i]) : nil }
        func set(_ field: Field, _ change: () -> Void) { if !held.contains(field) { change() } }

        switch d[9] {
        case Command.audioStatus:
            applyBattery(d, at: 14, model: model)
            let base = model == .buds ? 20 : 16
            set(.volume) { volume = min(Int(d[base + 1]), 30) }
            set(.balance) { balance = min(Int(d[base + 3]), 100) }
            set(.sidetone) { sidetone = min(Int(d[base + 4]), 10) }
        case Command.battery:
            applyBattery(d, at: 13, model: model)
        case Command.volume:
            set(.volume) { volume = min(Int(d[14]), 30) }
        case Command.balance:
            set(.balance) { balance = min(Int(d[13]), 100) }
        case Command.sidetone:
            set(.sidetone) { sidetone = min(Int(d[13]), 10) }
        case Command.noiseStatus:
            micMuted = d[13] == 1
            set(.noise) { applyNoise(d, at: 16) }
        case Command.noise:
            set(.noise) { applyNoise(d, at: 13) }
        case Command.microphone:
            micMuted = d[13] == 1
        case Command.micAttached:
            micAttached = d[13] == 0
        case Command.systemStatus:
            // The Buds hold language and voice guide one byte earlier.
            let base = model == .buds ? 20 : 21
            set(.startupNoise) { startupNoise = d[13] <= 3 ? Int(d[13]) : nil }
            set(.autoOff) { autoOff = d[18] == 0xFF ? nil : Int(d[18]) }
            set(.language) { language = d[base] <= 2 ? Int(d[base]) : nil }
            set(.voiceGuide) { voiceGuide = d[base + 1] == 0xFF ? nil : d[base + 1] == 1 }
            if model == .h9ii { micAttached = d[24] == 0 }
        default:
            break
        }
        return true

        func applyNoise(_ d: [UInt8], at i: Int) {
            guard let mode = NoiseMode(rawValue: Int(d[i])) else { return }
            noise = mode
            if d[i + 1] <= 20 { ambientLevel = max(1, Int(d[i + 1])) }
            focusOnVoice = d[i + 3] == 1
        }

        func applyBattery(_ d: [UInt8], at i: Int, model: Model) {
            switch model {
            case .buds:  // (charging, level) for left, right and case
                batteryLeft = level(i + 1)
                batteryRight = level(i + 3)
                batteryCase = level(i + 5)
            case .h9ii:
                charging = d[i] == 1
                battery = level(i + 1)
            }
        }
    }
}
