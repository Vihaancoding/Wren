import AppKit
import SwiftUI

/// Video calls. A tab that has the camera or microphone open is "in a call": it is protected from
/// being archived or put to sleep, it can float over other tabs, you can jump back to it from
/// anywhere, and while a call runs Wren keeps itself responsive and frees memory from tabs you
/// aren't using. Detection is WebKit's own capture state, so it works on any site.
extension BrowserState {
    /// The tab in the call, if any.
    var callTab: BrowserTab? {
        allTabs.first { $0.id == callTabID } ?? allTabs.first { $0.isInCall }
    }

    /// True when a call is running and you are looking at something else.
    var callIsInBackground: Bool {
        guard let id = callTabID else { return false }
        return selectedTab?.id != id
    }

    /// Called whenever a tab starts or stops using the camera or microphone.
    func callStateChanged() {
        let id = allTabs.first { $0.isInCall }?.id
        guard id != callTabID else { return }
        let started = callTabID == nil && id != nil
        let ended = callTabID != nil && id == nil
        callTabID = id
        if started {
            // Without this macOS may slow Wren's timers and rendering once its window is covered
            // or only a floating video is showing, which is when a call stutters.
            callActivity = ProcessInfo.processInfo.beginActivity(
                options: [.userInitiated, .latencyCritical], reason: "Video call")
        }
        if ended, let activity = callActivity {
            ProcessInfo.processInfo.endActivity(activity)
            callActivity = nil
        }
        if started || ended {
            // The sleep rules differ during a call: re-plan and sweep now.
            sleepManager.reschedule()
        }
    }

    /// ⌃⌘J: jumps to the call, from any tab or Space.
    func returnToCall() {
        guard let tab = callTab else {
            NSSound.beep()
            return
        }
        withAnimation(DS.Motion.standard) { select(tab) }
    }

    /// Floats the call's video over your other windows, or puts it back. Works from any tab.
    func toggleCallFloat() {
        guard let tab = callTab, let webView = tab.webView else {
            NSSound.beep()
            return
        }
        webView.evaluateJavaScript(Self.toggleCallPictureInPictureScript, in: nil, in: .defaultClient) { [weak tab] result in
            let outcome = (try? result.get()) as? String
            Task { @MainActor in
                // Coming back to the call tab puts the video back in the page.
                if outcome == "entered" { tab?.autoPictureInPicture = true }
                if outcome == "none" { NSSound.beep() }
            }
        }
    }

    /// Picks the video to float: a live stream (what a call is made of) before any other video,
    /// and the largest one, whether or not it is muted or small. Page JavaScript only decides
    /// which element to hand to WebKit's own Picture in Picture.
    nonisolated private static let pickCallVideoScript = """
    const area = (v) => { const r = v.getBoundingClientRect(); return r.width * r.height; };
    const pickCallVideo = () => {
      const videos = Array.from(document.querySelectorAll('video'))
        .filter((v) => !v.disablePictureInPicture && v.readyState > 0 && area(v) > 0 &&
          v.webkitPresentationMode !== 'picture-in-picture');
      const live = videos.filter((v) => v.srcObject);
      return (live.length ? live : videos).sort((a, b) => area(b) - area(a))[0];
    };
    const floatCall = () => {
      const video = pickCallVideo();
      if (!video || !video.webkitSupportsPresentationMode ||
          !video.webkitSupportsPresentationMode('picture-in-picture')) { return false; }
      video.webkitSetPresentationMode('picture-in-picture');
      return true;
    };
    """

    /// Floats the call when you leave its tab.
    nonisolated static let callPictureInPictureScript = """
    (() => {
      \(pickCallVideoScript)
      if (document.pictureInPictureElement) { return false; }
      return floatCall();
    })()
    """

    /// "entered", "exited" or "none".
    nonisolated static let toggleCallPictureInPictureScript = """
    (() => {
      \(pickCallVideoScript)
      const inPiP = Array.from(document.querySelectorAll('video'))
        .filter((v) => v.webkitPresentationMode === 'picture-in-picture');
      if (inPiP.length || document.pictureInPictureElement) {
        inPiP.forEach((v) => v.webkitSetPresentationMode('inline'));
        if (document.pictureInPictureElement) { document.exitPictureInPicture(); }
        return 'exited';
      }
      return floatCall() ? 'entered' : 'none';
    })()
    """
}
