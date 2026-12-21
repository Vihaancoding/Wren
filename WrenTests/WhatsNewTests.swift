import XCTest
@testable import Wren

final class WhatsNewTests: XCTestCase {
    private func release(_ version: String, tour: Bool = false) -> WhatsNewRelease {
        WhatsNewRelease(version: version, headline: "h", summary: "s",
                        items: [.init(symbol: "sparkles", title: "t", detail: "d")],
                        tour: tour ? [.init(symbol: "sparkles", title: "t", body: "b")] : [])
    }

    private var catalog: [WhatsNewRelease] {
        [release("1.3.0", tour: true), release("1.2.5"), release("1.4.0"), release("1.3.1")]
    }

    func testAnUpdateShowsEverythingBetweenTheTwoVersionsOldestFirst() {
        let shown = WhatsNew.releases(after: "1.2.5", upTo: "1.3.1", in: catalog)
        XCTAssertEqual(shown.map(\.version), ["1.3.0", "1.3.1"])
    }

    func testReleasesNewerThanTheRunningVersionAreNotShown() {
        XCTAssertEqual(WhatsNew.releases(after: "1.2.0", upTo: "1.3.0", in: catalog).map(\.version), ["1.2.5", "1.3.0"])
    }

    func testNoRecordFallsBackToTheBaseline() {
        let shown = WhatsNew.releases(after: nil, upTo: "9.0.0", in: [release("1.2.4"), release("1.2.5")])
        XCTAssertEqual(shown.map(\.version), ["1.2.5"])
    }

    func testLaunchOnANewInstallOnlyRecords() {
        let decision = WhatsNew.launchDecision(lastSeen: nil, current: "1.3.1", isNewInstall: true, in: catalog)
        XCTAssertEqual(decision, .init(show: [], record: "1.3.1"))
    }

    func testLaunchAfterAnUpdateShowsOnceThenRecords() {
        let decision = WhatsNew.launchDecision(lastSeen: "1.2.5", current: "1.3.1", isNewInstall: false, in: catalog)
        XCTAssertEqual(decision.show.map(\.version), ["1.3.0", "1.3.1"])
        XCTAssertEqual(decision.record, "1.3.1")
        XCTAssertTrue(decision.show.contains { $0.isMajor })
    }

    func testLaunchOnTheSameVersionOrADowngradeChangesNothing() {
        XCTAssertEqual(WhatsNew.launchDecision(lastSeen: "1.3.1", current: "1.3.1", isNewInstall: false, in: catalog),
                       .init(show: [], record: nil))
        XCTAssertEqual(WhatsNew.launchDecision(lastSeen: "1.3.1", current: "1.3.0", isNewInstall: false, in: catalog),
                       .init(show: [], record: nil))
    }

    func testAnUpdateWithNoEntryStillRecordsTheVersion() {
        let decision = WhatsNew.launchDecision(lastSeen: "1.3.1", current: "1.3.2", isNewInstall: false, in: catalog)
        XCTAssertEqual(decision, .init(show: [], record: "1.3.2"))
    }

    func testPrereleaseAndGarbageVersionsAreIgnored() {
        XCTAssertEqual(WhatsNew.launchDecision(lastSeen: "1.0", current: "1.4.0-beta", isNewInstall: false, in: catalog),
                       .init(show: [], record: nil))
        XCTAssertEqual(WhatsNew.launchDecision(lastSeen: "1.0", current: "dev", isNewInstall: false, in: catalog),
                       .init(show: [], record: nil))
    }

    func testNewestFallsBackForADevelopmentBuild() {
        XCTAssertEqual(WhatsNew.newest(upTo: "1.3.0", in: catalog)?.version, "1.3.0")
        XCTAssertEqual(WhatsNew.newest(upTo: "1.0", in: catalog)?.version, "1.4.0")
    }

    func testProgressIsKeptInItsOwnStore() throws {
        let suite = "wren-whatsnew-\(UUID().uuidString)"
        let defaults = try XCTUnwrap(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        let progress = WhatsNewProgress(defaults: defaults)
        XCTAssertNil(progress.lastSeen)
        progress.record("1.3.1")
        XCTAssertEqual(progress.lastSeen, "1.3.1")
    }

    /// Catches a typo in the shipped list: every entry needs a real version, words and a unique version.
    func testTheShippedCatalogIsWellFormed() {
        let versions = WhatsNew.releases.map(\.version)
        XCTAssertEqual(Set(versions).count, versions.count, "duplicate version")
        for release in WhatsNew.releases {
            XCTAssertNotNil(AppVersion(release.version), release.version)
            XCTAssertFalse(release.headline.isEmpty, release.version)
            XCTAssertFalse(release.summary.isEmpty, release.version)
            XCTAssertFalse(release.items.isEmpty, release.version)
            for item in release.items {
                XCTAssertFalse(item.title.isEmpty || item.detail.isEmpty, release.version)
            }
            for step in release.tour {
                XCTAssertFalse(step.title.isEmpty || step.body.isEmpty, release.version)
            }
        }
        XCTAssertNotNil(AppVersion(WhatsNew.baseline))
    }
}
