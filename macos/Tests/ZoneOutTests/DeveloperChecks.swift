import SwiftUI
import XCTest
@testable import ZoneOut

/// Skipped unless asked for by an environment variable.
@MainActor
final class DeveloperChecks: XCTestCase {
    /// ZONEOUT_SNAPSHOTS=<folder> renders each screen to a PNG.
    func testSnapshots() throws {
        guard let folder = ProcessInfo.processInfo.environment["ZONEOUT_SNAPSHOTS"] else { throw XCTSkip() }
        var state = HeadsetState(batteryLeft: 98, batteryRight: 17, batteryCase: 67)
        state.volume = 21
        state.noise = .cancelling
        state.startupNoise = 3; state.autoOff = 15; state.language = 0; state.voiceGuide = true
        var ambient = state
        ambient.noise = .ambient; ambient.micMuted = true; ambient.balance = 30; ambient.sidetone = 4
        ambient.batteryLeft = nil

        func panel(_ h: Headset) -> AnyView { AnyView(PanelView(headset: h, openSettings: {})) }
        let connected = Headset(link: .connected, state: state)
        let views: [(String, AnyView)] = [
            ("panel", panel(connected)),
            ("panel-ambient", panel(Headset(link: .connected, state: ambient))),
            ("panel-switch", panel(Headset(link: .wrongSwitch))),
            ("panel-unlinked", panel(Headset(link: .notLinked))),
        ]
        func save(_ view: NSView, _ name: String) throws {
            RunLoop.main.run(until: .now + 0.3)
            let rep = try XCTUnwrap(NSBitmapImageRep(
                bitmapDataPlanes: nil, pixelsWide: Int(view.bounds.width * 2), pixelsHigh: Int(view.bounds.height * 2),
                bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0))
            rep.size = view.bounds.size
            view.cacheDisplay(in: view.bounds, to: rep)
            let url = URL(fileURLWithPath: folder).appendingPathComponent("\(name).png")
            try rep.representation(using: .png, properties: [:])?.write(to: url)
        }
        // The whole settings window, including its title bar and tabs.
        let settings = makeSettingsWindow(headset: connected)
        let tabs = try XCTUnwrap(settings.contentViewController as? NSTabViewController)
        for index in tabs.tabViewItems.indices {
            tabs.selectedTabViewItemIndex = index
            RunLoop.main.run(until: .now + 0.5)
            try save(try XCTUnwrap(settings.contentView?.superview), "window-\(index)")
        }
        for (name, view) in views {
            for dark in [false, true] {
                let host = NSHostingView(rootView: view.background(Color(nsColor: .windowBackgroundColor)))
                let window = NSWindow(contentRect: .zero, styleMask: [.titled], backing: .buffered, defer: false)
                window.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
                window.contentView = host
                window.setContentSize(host.fittingSize)
                try save(host, "\(name)-\(dark ? "dark" : "light")")
            }
        }
    }

    /// ZONEOUT_LIVE=1 changes each setting on the connected headset and restores it.
    func testLiveHeadset() async throws {
        guard ProcessInfo.processInfo.environment["ZONEOUT_LIVE"] != nil else { throw XCTSkip() }
        let writer = Headset()
        writer.start()
        let deadline = ContinuousClock.now + .seconds(8)
        while writer.link != .connected, .now < deadline { try await Task.sleep(for: .milliseconds(100)) }
        XCTAssertEqual(writer.link, .connected)
        guard writer.link == .connected else { return }
        let original = writer.state
        print("LIVE", original)

        // A second connection has no local values, so it sees only what the headset reports.
        func readBack() async throws -> HeadsetState {
            // Ten queued changes leave 60 ms apart, so let them all go out first.
            try await Task.sleep(for: .milliseconds(1200))
            let reader = Headset()
            reader.start()
            let deadline = ContinuousClock.now + .seconds(8)
            while reader.link != .connected, .now < deadline { try await Task.sleep(for: .milliseconds(50)) }
            XCTAssertEqual(reader.link, .connected)
            return reader.state
        }

        writer.setVolume(original.volume > 0 ? original.volume - 1 : 1)
        writer.setBalance(original.balance == 50 ? 40 : 50)
        writer.setSidetone(original.sidetone == 1 ? 0 : 1)
        writer.setAmbientLevel(original.ambientLevel == 10 ? 11 : 10)
        writer.setFocusOnVoice(!original.focusOnVoice)
        writer.setNoise(original.noise == .ambient ? .off : .ambient)
        if let v = original.autoOff { writer.setAutoOff(v == 0 ? 15 : 0) }
        if let v = original.startupNoise { writer.setStartupNoise(v == 3 ? 0 : 3) }
        if let v = original.voiceGuide { writer.setVoiceGuide(!v) }
        if let v = original.language { writer.setLanguage(v == 0 ? 1 : 0) }
        var expected = writer.state
        let changed = try await readBack()

        writer.setVolume(original.volume)
        writer.setBalance(original.balance)
        writer.setSidetone(original.sidetone)
        writer.setAmbientLevel(original.ambientLevel)
        writer.setFocusOnVoice(original.focusOnVoice)
        writer.setNoise(original.noise)
        if let v = original.autoOff { writer.setAutoOff(v) }
        if let v = original.startupNoise { writer.setStartupNoise(v) }
        if let v = original.voiceGuide { writer.setVoiceGuide(v) }
        if let v = original.language { writer.setLanguage(v) }
        var restored = try await readBack()

        print("CHANGED ", changed)
        print("RESTORED", restored)
        // Batteries may tick over during the test.
        func ignoringBattery(_ s: inout HeadsetState) {
            s.batteryLeft = nil; s.batteryRight = nil; s.batteryCase = nil; s.battery = nil
        }
        var changedOnly = changed, before = original
        ignoringBattery(&changedOnly); ignoringBattery(&expected)
        ignoringBattery(&restored); ignoringBattery(&before)
        XCTAssertEqual(changedOnly, expected)
        XCTAssertEqual(restored, before)
    }
}
