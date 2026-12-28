import Foundation
@preconcurrency import IOKit.hid

/// The USB transceiver. Opened shared, so media keys and the CLI keep working.
@MainActor
final class Receiver {
    enum Presence: Equatable { case absent, wrongSwitch, ready(Model) }

    var onPresence: (Presence) -> Void = { _ in }
    var onReport: ([UInt8]) -> Void = { _ in }

    private let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
    private var devices: [IOHIDDevice] = []
    private var active: IOHIDDevice?
    /// USB writes can block for a moment, so they stay off the main thread.
    private let writes = DispatchQueue(label: "zoneout.hid.writes")

    func start() {
        let ids = [Model.budsProductID, Model.h9iiProductID, Model.budsMobileProductID]
        let matches = ids.map { [kIOHIDVendorIDKey: Model.vendorID, kIOHIDProductIDKey: $0] }
        IOHIDManagerSetDeviceMatchingMultiple(manager, matches as CFArray)

        let context = Unmanaged.passUnretained(self).toOpaque()
        IOHIDManagerRegisterDeviceMatchingCallback(manager, { context, _, _, device in
            let me = Unmanaged<Receiver>.fromOpaque(context!).takeUnretainedValue()
            MainActor.assumeIsolated { me.added(device) }
        }, context)
        IOHIDManagerRegisterDeviceRemovalCallback(manager, { context, _, _, device in
            let me = Unmanaged<Receiver>.fromOpaque(context!).takeUnretainedValue()
            MainActor.assumeIsolated { me.removed(device) }
        }, context)
        IOHIDManagerRegisterInputReportCallback(manager, { context, _, sender, _, _, report, length in
            let me = Unmanaged<Receiver>.fromOpaque(context!).takeUnretainedValue()
            let bytes = Array(UnsafeBufferPointer(start: report, count: length))
            MainActor.assumeIsolated { me.received(bytes, from: sender) }
        }, context)

        // Common modes keep reports flowing while a slider or menu is tracking.
        IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        IOHIDManagerOpen(manager, IOOptionBits(kIOHIDOptionsTypeNone))
    }

    func send(_ packet: [UInt8]) {
        guard let device = active else { return }
        writes.async {
            IOHIDDeviceSetReport(device, kIOHIDReportTypeOutput, CFIndex(packet[0]), packet, packet.count)
        }
    }

    private func productID(_ device: IOHIDDevice) -> Int {
        IOHIDDeviceGetProperty(device, kIOHIDProductIDKey as CFString) as? Int ?? 0
    }

    private func added(_ device: IOHIDDevice) {
        guard !devices.contains(where: { $0 === device }) else { return }
        devices.append(device)
        update()
    }

    private func removed(_ device: IOHIDDevice) {
        devices.removeAll { $0 === device }
        if active === device { active = nil }
        update()
    }

    private func received(_ bytes: [UInt8], from sender: UnsafeMutableRawPointer?) {
        guard let active, sender == Unmanaged.passUnretained(active).toOpaque() else { return }
        onReport(bytes)
    }

    private func update() {
        if active == nil { active = devices.first { Model(productID: productID($0)) != nil } }
        if let active, let model = Model(productID: productID(active)) {
            onPresence(.ready(model))
        } else {
            onPresence(devices.isEmpty ? .absent : .wrongSwitch)
        }
    }
}
