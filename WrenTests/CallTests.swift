import XCTest
import WebKit
@testable import Wren

/// Video calls: which tabs count as a call, what a call changes about sleeping, and the page
/// scripts that float it. Nothing here opens a camera or a real call.
final class CallTests: XCTestCase {
    func testCameraOrMicrophoneInUseIsACall() {
        let none = WKMediaCaptureState.none
        XCTAssertFalse(WebViewController.isCapturing(camera: none, microphone: none))
        XCTAssertTrue(WebViewController.isCapturing(camera: .active, microphone: none))
        XCTAssertTrue(WebViewController.isCapturing(camera: none, microphone: .active))
        // Muted in the page still means the call has the device open.
        XCTAssertTrue(WebViewController.isCapturing(camera: none, microphone: .muted))
    }

    func testACallShortensTheSleepTimeButNeverTurnsNeverIntoSleeping() {
        let short = CallPower.sleepSeconds
        XCTAssertEqual(TabSleepManager.effectiveSleep(configured: 600, inCall: true), short)
        XCTAssertEqual(TabSleepManager.effectiveSleep(configured: 600, inCall: false), 600)
        // Already shorter than the call limit: left alone.
        XCTAssertEqual(TabSleepManager.effectiveSleep(configured: 30, inCall: true), 30)
        // "Never sleep" is the user's choice, call or not.
        XCTAssertNil(TabSleepManager.effectiveSleep(configured: nil, inCall: true))
    }

    func testLowPowerModeSleepsSoonerAndTheSettingTurnsItAllOff() {
        XCTAssertEqual(TabSleepManager.effectiveSleep(configured: 600, inCall: true, lowPowerMode: true),
                       CallPower.lowPowerSleepSeconds)
        XCTAssertLessThan(CallPower.lowPowerSleepSeconds, CallPower.sleepSeconds)
        // "Save power during calls" off: nothing changes during a call.
        XCTAssertEqual(TabSleepManager.effectiveSleep(configured: 600, inCall: true, savingPower: false, lowPowerMode: true), 600)
    }

    func testSavingPowerIsOnUnlessTurnedOff() throws {
        let suite = "wren-callpower-\(UUID().uuidString)"
        let defaults = try XCTUnwrap(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        XCTAssertTrue(CallPower.isOn(defaults))
        defaults.set(false, forKey: CallPower.key)
        XCTAssertFalse(CallPower.isOn(defaults))
        XCTAssertEqual(CallPower.maxCameraHeight, 720)
        XCTAssertEqual(CallPower.maxCameraFrameRate, 30)
    }

    /// The page script and the Swift limits must agree.
    @MainActor
    func testTheCameraCapInThePageMatchesTheLimits() {
        let shim = PermissionBridge.shim
        XCTAssertTrue(shim.contains("s.height > \(CallPower.maxCameraHeight)"))
        XCTAssertTrue(shim.contains("max: \(CallPower.maxCameraHeight)"))
        XCTAssertTrue(shim.contains("s.frameRate > \(CallPower.maxCameraFrameRate)"))
        XCTAssertTrue(shim.contains("max: \(CallPower.maxCameraFrameRate)"))
    }

    @MainActor
    func testATabIsNotInACallByDefault() {
        XCTAssertFalse(BrowserTab(url: nil, title: "New Tab").isInCall)
    }

    func testFloatScriptsPreferLiveStreamsAndUseWebKitsOwnPictureInPicture() {
        for script in [BrowserState.callPictureInPictureScript, BrowserState.toggleCallPictureInPictureScript] {
            XCTAssertTrue(script.contains("srcObject"), "a call's video is a live stream")
            XCTAssertTrue(script.contains("webkitSetPresentationMode('picture-in-picture')"))
            XCTAssertTrue(script.contains("floatCall()"))
        }
        XCTAssertTrue(BrowserState.toggleCallPictureInPictureScript.contains("'exited'"))
    }
}
