import XCTest
@testable import ZoneOut

final class ProtocolTests: XCTestCase {
    private func report(_ hex: String) -> [UInt8] {
        let bytes = hex.split(separator: " ").map { UInt8($0, radix: 16)! }
        return bytes + [UInt8](repeating: 0, count: 64 - bytes.count)
    }

    // Captured from INZONE Buds (054c:0ec2).
    private let audio = "02 19 04 ff 16 00 96 c3 14 06 10 01 00 04 00 62 00 61 ff 43 00 13 ff 32 00 ff d0"
    private let noise = "02 16 04 ff 13 00 96 c3 14 07 10 01 00 00 ff ff 01 14 ff 00 01 01 01 9a"
    private let system = "02 16 04 ff 13 00 96 c3 14 08 10 01 00 03 ff ff ff ff 0f ff 00 01 00 94"

    func testReadsBuds() {
        var s = HeadsetState()
        for r in [audio, noise, system] { XCTAssertTrue(s.apply(report(r), model: .buds)) }
        XCTAssertEqual([s.batteryLeft, s.batteryRight, s.batteryCase], [98, 97, 67])
        XCTAssertEqual([s.volume, s.balance, s.sidetone], [19, 50, 0])
        XCTAssertEqual(s.noise, .cancelling)
        XCTAssertEqual(s.ambientLevel, 20)
        XCTAssertEqual([s.startupNoise, s.autoOff, s.language], [3, 15, 0])
        XCTAssertEqual(s.voiceGuide, true)
        XCTAssertFalse(s.micMuted)
        XCTAssertEqual(s.lowestBattery, 97)
    }

    func testDockedBudHasNoLevel() {
        var s = HeadsetState()
        s.apply(report(audio.replacingOccurrences(of: "00 62 00 61", with: "ff ff 00 61")), model: .buds)
        XCTAssertNil(s.batteryLeft)
        XCTAssertEqual(s.lowestBattery, 97)
    }

    func testHeldFieldIsNotOverwritten() {
        var s = HeadsetState()
        s.volume = 7
        s.apply(report(audio), model: .buds, held: [.volume])
        XCTAssertEqual(s.volume, 7)
        XCTAssertEqual(s.batteryLeft, 98)
    }

    func testIgnoresTheTransceiverAndShortReports() {
        var s = HeadsetState()
        XCTAssertFalse(s.apply(report("02 0e 04 ff 0b 00 96 c3 12 01 10 01 00 01 01 7f"), model: .buds))
        XCTAssertFalse(s.apply([0x02, 0x00], model: .buds))
    }

    func testChecksumsMatchSpecs() {
        // Constants from the command table in SPECS.md: (sequence + value + constant) & 0xFF.
        func check(_ cmd: UInt8, _ params: [UInt8], at: Int, _ value: Int, _ constant: Int) {
            let p = Packet.write(cmd, params, sequence: 9)
            XCTAssertEqual(p.count, 64)
            XCTAssertEqual(Int(p[at]), (9 + value + constant) & 0xFF)
        }
        check(Command.volume, [0, 20, 0xFF], at: 16, 20, 0xBC)
        check(Command.balance, [70], at: 14, 70, 0xBE)
        check(Command.sidetone, [4, 0xFF], at: 15, 4, 0xBE)
        check(Command.noise, [2, 12, 0xFF, 1], at: 17, 2 + 12 + 1, 0xDC)
        check(Command.voiceGuide, [1], at: 14, 1, 0x20)
        check(Command.language, [2], at: 14, 2, 0x1F)
        check(Command.startupNoise, [3], at: 14, 3, 0xDF)
        XCTAssertEqual(Packet.read(0x06)[13], 0x06 + 0x9C)
    }
}
