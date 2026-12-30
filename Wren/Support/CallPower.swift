import Foundation

/// Saving power during a video call without hurting the call. Two things change while a call runs,
/// and only if "Save power during calls" is on (the default):
/// - Your camera is held to 720p at 30 frames a second. Call sites send about that to everyone
///   anyway, but they often open the camera at 1080p or 60 fps, and capturing and encoding
///   that costs a lot of energy for no visible gain.
/// - Tabs you aren't using go to sleep after two minutes (one in Low Power Mode) instead of the
///   usual setting, so they stop using CPU and memory. The call's own tab never sleeps.
/// Nothing is done to the call's audio, to what you receive, or to a screen share.
enum CallPower {
    static let key = "saveCallPower"
    static let maxCameraHeight = 720
    static let maxCameraFrameRate = 30
    /// Other tabs sleep after this long during a call, normally and in Low Power Mode.
    static let sleepSeconds: TimeInterval = 120
    static let lowPowerSleepSeconds: TimeInterval = 60

    static func isOn(_ defaults: UserDefaults = .standard) -> Bool {
        defaults.object(forKey: key) as? Bool ?? true
    }
}
