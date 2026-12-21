import SwiftUI

/// The card shown once after an update: what this version is, and for big releases a short tour.
/// Page 0 lists what changed; the tour pages follow it, one per feature.
struct WhatsNewView: View {
    @EnvironmentObject private var state: BrowserState
    let releases: [WhatsNewRelease]
    /// 0 is the overview; 1… are tour steps.
    @State private var page = 0
    @FocusState private var cardFocused: Bool

    private var steps: [WhatsNewRelease.TourStep] { releases.flatMap(\.tour) }
    private var inTour: Bool { page > 0 }
    private var step: WhatsNewRelease.TourStep? { inTour ? steps[page - 1] : nil }
    private var isLastPage: Bool { page == steps.count }
    private var version: String { state.updates.currentVersion }

    /// Esc closes the card, except while the command bar, find bar or a Peek is open: those
    /// handle their own Esc.
    private var escapeShortcut: KeyboardShortcut? {
        state.commandBarVisible || state.findBarVisible || state.peekTab != nil ? nil : .cancelAction
    }

    var body: some View {
        card
            .padding(DS.Spacing.lg)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottomTrailing)
            .onAppear {
                Task { @MainActor in
                    try? await Task.sleep(for: .milliseconds(250))
                    cardFocused = true
                }
            }
    }

    private var card: some View {
        VStack(alignment: .leading, spacing: DS.Spacing.md) {
            header
            Group {
                if let step {
                    tourPage(step)
                } else {
                    overview
                }
            }
            .id(page)
            .transition(.opacity)
            if !steps.isEmpty && inTour { dots }
            buttons
        }
        .padding(DS.Spacing.lg)
        .frame(width: 360)
        .floatingSurface(shadowRadius: 28)
        .focusable()
        .focusEffectDisabled()
        .focused($cardFocused)
        .onKeyPress(.return) {
            primaryAction()
            return .handled
        }
        .animation(DS.Motion.quick, value: page)
        .accessibilityElement(children: .contain)
        .accessibilityLabel("What’s New in Wren")
        .accessibilityIdentifier("whats-new")
    }

    // MARK: Header

    private var header: some View {
        HStack(alignment: .center, spacing: DS.Spacing.sm) {
            Image(systemName: step?.symbol ?? "sparkles")
                .font(.system(size: 20, weight: .regular))
                .foregroundStyle(.tint)
                .frame(width: 36, height: 36)
                .accessibilityHidden(true)
            Text(step?.title ?? "What’s new in Wren \(version)")
                .font(.system(size: 17, weight: .semibold))
                .foregroundStyle(DS.Palette.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("whats-new-title")
            Spacer(minLength: 0)
            Button { state.closeWhatsNew() } label: {
                Image(systemName: "xmark")
                    .font(.system(size: DS.Icon.inline, weight: .semibold))
                    .foregroundStyle(DS.Palette.textSecondary)
                    .frame(width: DS.Sidebar.pillButton, height: DS.Sidebar.pillButton)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .keyboardShortcut(escapeShortcut)
            .help("Close (Esc)")
            .accessibilityLabel("Close What’s New")
            .accessibilityIdentifier("whats-new-close")
        }
    }

    // MARK: Overview

    private var overview: some View {
        VStack(alignment: .leading, spacing: DS.Spacing.sm) {
            ScrollView(.vertical, showsIndicators: false) {
                VStack(alignment: .leading, spacing: DS.Spacing.md) {
                    ForEach(releases.reversed()) { release in
                        releaseSection(release)
                    }
                }
            }
            .frame(maxHeight: 340)
            if !steps.isEmpty {
                Text("This update has a short tour of its biggest features.")
                    .font(DS.Font.secondary)
                    .foregroundStyle(DS.Palette.textTertiary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private func releaseSection(_ release: WhatsNewRelease) -> some View {
        VStack(alignment: .leading, spacing: DS.Spacing.xs) {
            if releases.count > 1 {
                Text("\(release.version) · \(release.headline)")
                    .font(DS.Font.rowEmphasized)
                    .foregroundStyle(DS.Palette.textPrimary)
                    .accessibilityAddTraits(.isHeader)
            }
            Text(release.summary)
                .font(.system(size: 14))
                .foregroundStyle(DS.Palette.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
            VStack(alignment: .leading, spacing: DS.Spacing.sm) {
                ForEach(release.items, id: \.title) { item in
                    HStack(alignment: .top, spacing: DS.Spacing.sm) {
                        Image(systemName: item.symbol)
                            .font(.system(size: 14))
                            .foregroundStyle(.tint)
                            .frame(width: 20)
                            .accessibilityHidden(true)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(item.title)
                                .font(DS.Font.rowEmphasized)
                                .foregroundStyle(DS.Palette.textPrimary)
                            Text(item.detail)
                                .font(DS.Font.secondary)
                                .foregroundStyle(DS.Palette.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    .accessibilityElement(children: .combine)
                }
            }
            .padding(.top, DS.Spacing.xxs)
        }
    }

    // MARK: Tour

    private func tourPage(_ step: WhatsNewRelease.TourStep) -> some View {
        VStack(alignment: .leading, spacing: DS.Spacing.sm) {
            Text(step.body)
                .font(.system(size: 14))
                .foregroundStyle(DS.Palette.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
            if step.shortcut != nil || step.whereToFind != nil {
                HStack(spacing: DS.Spacing.xs) {
                    if let shortcut = step.shortcut {
                        Text(shortcut)
                            .font(DS.Font.shortcut)
                            .foregroundStyle(DS.Palette.textPrimary)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 2)
                            .background(DS.Palette.fill, in: RoundedRectangle(cornerRadius: 5))
                            .accessibilityLabel(step.spokenShortcut ?? shortcut)
                    }
                    if let place = step.whereToFind {
                        Text(place)
                            .font(DS.Font.secondary)
                            .foregroundStyle(DS.Palette.textSecondary)
                    }
                }
                .padding(.top, DS.Spacing.xxs)
            }
        }
    }

    private var dots: some View {
        HStack(spacing: 6) {
            ForEach(0..<steps.count, id: \.self) { index in
                Circle()
                    .fill(index + 1 == page ? DS.Palette.textPrimary : DS.Palette.textTertiary.opacity(0.4))
                    .frame(width: 6, height: 6)
                    .accessibilityHidden(true)
            }
            Spacer(minLength: 0)
            Text("\(page) of \(steps.count)")
                .font(DS.Font.secondary)
                .foregroundStyle(DS.Palette.textTertiary)
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Step \(page) of \(steps.count)")
    }

    // MARK: Buttons

    private var buttons: some View {
        HStack(spacing: DS.Spacing.xs) {
            if inTour {
                Button("Back") { page -= 1 }
                    .accessibilityIdentifier("whats-new-back")
            } else if !steps.isEmpty {
                Button("Done") { state.closeWhatsNew() }
                    .accessibilityIdentifier("whats-new-done")
            }
            Spacer(minLength: 0)
            Button(primaryTitle) { primaryAction() }
                .buttonStyle(.borderedProminent)
                .accessibilityIdentifier("whats-new-next")
        }
    }

    private var primaryTitle: String {
        if !inTour { return steps.isEmpty ? "Done" : "Take the Tour" }
        return isLastPage ? "Done" : "Next"
    }

    private func primaryAction() {
        if !inTour {
            if steps.isEmpty { state.closeWhatsNew() } else { page = 1 }
        } else if isLastPage {
            state.closeWhatsNew()
        } else {
            page += 1
        }
    }
}
