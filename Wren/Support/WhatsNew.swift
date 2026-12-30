import Foundation

/// What a release changed, written for the people using Wren. Shown once after an update
/// ("What's New"). A release with `tour` steps is a major one: the card then offers a short tour
/// of its headline features.
struct WhatsNewRelease: Identifiable, Equatable {
    struct Item: Equatable {
        let symbol: String
        let title: String
        let detail: String
    }

    struct TourStep: Equatable {
        let symbol: String
        let title: String
        let body: String
        /// Keys to press, e.g. "⌘Y".
        var shortcut: String? = nil
        /// What VoiceOver reads for `shortcut`, which it reads poorly as symbols.
        var spokenShortcut: String? = nil
        /// Where to find it when there is no shortcut, e.g. "Settings › Proxy".
        var whereToFind: String? = nil
    }

    let version: String
    /// A few words: what this release is about.
    let headline: String
    /// One or two sentences: what this release is.
    let summary: String
    let items: [Item]
    var tour: [TourStep] = []

    var id: String { version }
    /// Major releases come with a tour.
    var isMajor: Bool { !tour.isEmpty }
}

/// The version history shown to users. Add an entry for every release: the release workflow warns
/// when the tag's version has none. A release missing from here is not an error. Whoever updates
/// across several versions sees all the entries between them in one card.
enum WhatsNew {
    /// Installs from before What's New existed have no record of the last version seen. They are
    /// treated as having seen this one, so an update shows them everything newer.
    static let baseline = "1.2.4"

    static let releases: [WhatsNewRelease] = [
        WhatsNewRelease(
            version: "1.3.0",
            headline: "Proxy, history clean-up and fixes",
            summary: "You can send your browsing through a proxy, delete single history entries, and a round of fixes makes imports, Google Docs and fullscreen more dependable.",
            items: [
                .init(symbol: "network", title: "Proxy toggle",
                      detail: "Send all browsing, private tabs included, through a SOCKS5 or HTTP proxy you set up in Settings › Proxy. Wren doesn't provide a proxy or a VPN."),
                .init(symbol: "trash", title: "Delete history entries",
                      detail: "Select one or more rows in History and press Delete, or right-click them."),
                .init(symbol: "square.and.arrow.down", title: "Dia import is more forgiving",
                      detail: "Choose Dia's folder, its User Data folder or a single profile folder: any of them works now."),
                .init(symbol: "folder", title: "Pinned folders stay closed",
                      detail: "A folder you close in the sidebar stays closed, per Space, instead of opening again."),
                .init(symbol: "doc.richtext", title: "Sharper Google Docs",
                      detail: "Pinch-zoom no longer blurs Docs, Sheets and Slides."),
                .init(symbol: "arrow.up.left.and.arrow.down.right", title: "Fullscreen fixes",
                      detail: "A page or video in fullscreen no longer turns black when you click."),
            ],
            tour: [
                .init(symbol: "network", title: "Browse through a proxy",
                      body: "Add a SOCKS5 or HTTP proxy, press Save, then switch it on. It applies to every Space and to private tabs. Wren doesn't run a proxy itself, and if yours stops working, pages fail instead of quietly going direct.",
                      whereToFind: "Settings › Proxy"),
                .init(symbol: "switch.2", title: "Switch it from the toolbar",
                      body: "Once a proxy is saved, a network icon appears next to the Library button. A green dot means it is on. The command bar also has Turn Proxy On and Off.",
                      shortcut: "⌘T", spokenShortcut: "Command T", whereToFind: "then type Proxy"),
                .init(symbol: "trash", title: "Delete what you don't want in History",
                      body: "Open History, click a row (Shift or ⌘-click for several), then press Delete. Clear History still empties the whole profile.",
                      shortcut: "⌘Y", spokenShortcut: "Command Y"),
            ]),
        WhatsNewRelease(
            version: "1.3.1",
            headline: "One-click updates fixed",
            summary: "Fixes the one-click update, which stopped with “no program inside” even though the update was fine.",
            items: [
                .init(symbol: "arrow.triangle.2.circlepath", title: "Update and Restart works",
                      detail: "Wren now checks the update correctly, replaces itself in Applications and restarts."),
            ]),
        WhatsNewRelease(
            version: "1.3.3",
            headline: "What's New, with tours",
            summary: "After an update, Wren now explains what changed. Big releases add a short tour of their main features.",
            items: [
                .init(symbol: "sparkles", title: "What's New after every update",
                      detail: "A card in the corner lists what changed, once, the first time you open a new version."),
                .init(symbol: "map", title: "Tours for big features",
                      detail: "Releases with major features offer a short walkthrough. Reopen any time from Help › What's New in Wren."),
            ]),
        WhatsNewRelease(
            version: "1.4.0",
            headline: "Video calls",
            summary: "Wren now knows when you are in a video call. It keeps the call safe, floats it over other tabs, takes you back with one key, and uses less power while it runs.",
            items: [
                .init(symbol: "video.fill", title: "Calls are marked",
                      detail: "A tab using your camera or microphone shows a red camera. It is never archived or put to sleep."),
                .init(symbol: "arrow.uturn.backward", title: "Back to your call",
                      detail: "Press ⌃⌘J, or click the red camera in the toolbar, from any tab or Space."),
                .init(symbol: "pip", title: "The call floats when you leave it",
                      detail: "Switch tabs and the call's video floats over your other windows. Come back and it returns to the page."),
                .init(symbol: "rectangle.on.rectangle", title: "Share the current tab",
                      detail: "When a site asks to share your screen, choose Current Tab: no extra macOS permission. Choose Window or Screen for smooth video."),
                .init(symbol: "bolt.badge.clock", title: "Less power during calls",
                      detail: "While a call runs, Wren holds your camera to 720p at 30 fps and puts tabs you aren't using to sleep after two minutes. Audio and what you receive aren't changed. Turn it off in Settings › General › Video calls."),
            ],
            tour: [
                .init(symbol: "video.fill", title: "Your call stays one key away",
                      body: "While a call is running in another tab, a red camera appears in the toolbar. Click it, or press the shortcut, to go straight back, even from another Space.",
                      shortcut: "⌃⌘J", spokenShortcut: "Control Command J"),
                .init(symbol: "pip", title: "Float the call",
                      body: "Leave the call's tab and its video floats over your other windows. You can also float it or put it back yourself from the Tabs menu or the command bar.",
                      whereToFind: "Tabs › Float Call"),
                .init(symbol: "rectangle.on.rectangle", title: "Share the current tab",
                      body: "When a site asks to share your screen, choose Share Current Tab. Wren shares the page you are looking at and follows you between tabs, without asking macOS for screen recording. It refreshes a few times a second, so pick Window or Screen for video.",
                      whereToFind: "when a site asks to share"),
            ]),
    ]

    /// The releases newer than `lastSeen` up to and including `current`, oldest first.
    static func releases(after lastSeen: String?, upTo current: String,
                         in catalog: [WhatsNewRelease] = WhatsNew.releases) -> [WhatsNewRelease] {
        guard let current = AppVersion(current), !current.isPrerelease else { return [] }
        let seen = AppVersion(lastSeen ?? baseline)
        return catalog
            .compactMap { release -> (AppVersion, WhatsNewRelease)? in
                AppVersion(release.version).map { ($0, release) }
            }
            .filter { version, _ in
                version <= current && (seen.map { version > $0 } ?? true)
            }
            .sorted { $0.0 < $1.0 }
            .map(\.1)
    }

    /// The newest release at or below `current`, or the newest there is (a development build
    /// has a low version number). For Help › What's New in Wren.
    static func newest(upTo current: String, in catalog: [WhatsNewRelease] = WhatsNew.releases) -> WhatsNewRelease? {
        let all = releases(after: "0", upTo: current, in: catalog)
        if let last = all.last { return last }
        return catalog.max { (AppVersion($0.version) ?? AppVersion("0")!) < (AppVersion($1.version) ?? AppVersion("0")!) }
    }

    /// What to do at launch.
    struct LaunchDecision: Equatable {
        /// Releases to show; empty shows nothing.
        var show: [WhatsNewRelease]
        /// The version to remember as seen, or nil to leave the record alone.
        var record: String?
    }

    /// - A new install has just had the Welcome Tour: nothing is news, so it only records the version.
    /// - An update shows everything between the last version seen and this one, once.
    /// - The same version, a downgrade or a development build change nothing.
    static func launchDecision(lastSeen: String?, current: String, isNewInstall: Bool,
                               in catalog: [WhatsNewRelease] = WhatsNew.releases) -> LaunchDecision {
        guard let running = AppVersion(current), !running.isPrerelease else { return LaunchDecision(show: [], record: nil) }
        if isNewInstall { return LaunchDecision(show: [], record: current) }
        if let lastSeen, let seen = AppVersion(lastSeen), running <= seen {
            return LaunchDecision(show: [], record: nil)
        }
        return LaunchDecision(show: releases(after: lastSeen, upTo: current, in: catalog), record: current)
    }
}

/// The last version whose What's New was shown, kept on this Mac only.
struct WhatsNewProgress {
    static let lastVersionKey = "whatsNewLastVersion"

    let defaults: UserDefaults

    var lastSeen: String? { defaults.string(forKey: Self.lastVersionKey) }

    func record(_ version: String) {
        defaults.set(version, forKey: Self.lastVersionKey)
    }
}
