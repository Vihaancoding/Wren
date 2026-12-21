import Foundation

extension BrowserState {
    /// After an update, shows what changed, once. Never in UI tests or unit tests, and never over
    /// the Welcome Tour (a new install has just had that, so it only records the version).
    func showWhatsNewIfUpdated() {
        guard Self.runsAutomaticUpdateChecks else { return }
        let decision = WhatsNew.launchDecision(lastSeen: whatsNewProgress.lastSeen,
                                               current: updates.currentVersion,
                                               isNewInstall: isNewInstall || onboardingVisible)
        // Remembered now, not when the card closes: quitting with it open must not bring it back.
        if let version = decision.record { whatsNewProgress.record(version) }
        guard !decision.show.isEmpty else { return }
        let releases = decision.show
        Task { @MainActor [weak self] in
            // After the window is up, so it never competes with startup.
            try? await Task.sleep(for: .milliseconds(1500))
            guard let self, !self.onboardingVisible else { return }
            self.whatsNewReleases = releases
        }
    }

    /// Help › What's New in Wren: the newest release's card, whenever you want it.
    func showWhatsNew() {
        guard let release = WhatsNew.newest(upTo: updates.currentVersion) else { return }
        whatsNewReleases = [release]
    }

    func closeWhatsNew() {
        whatsNewReleases = []
    }
}
