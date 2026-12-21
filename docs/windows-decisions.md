# Windows port decisions

This document picks one Windows option for each part ("strand") of the Mac app, then sets out the final stack and a build order.

**How the verdicts were made.**
- One Haiku subagent judged each strand, seven in all.
- Each agent was given only two things: its strand's two options from [`windows-options.md`](windows-options.md), and the matching sections of [`mac-app-spec.md`](mac-app-spec.md). It used no web search and read no other file.
- Each agent argued for one option, then against that same option, then picked a winner with a one-sentence reason.
- The verdicts below are condensed from their reports. Each "My judgment" column is the author's own assessment, made before the agents ran.

## Verdicts

| # | Strand | Haiku's winner | Haiku's one-sentence reason | My judgment | Conflict? |
|---|---|---|---|---|---|
| 1 | Browser engine | **A: WebView2** | Covers per-profile storage, sleeping background tabs, link and pop-up routing and WinUI 3 hosting with a sandboxed, free, Windows-native runtime. CefSharp lacks a WinUI 3 control, has no sandbox and adds about 150 MB of Chromium per install. | A | No |
| 2 | Window and sidebar UI | **A: WinUI 3** | The closest native match to Mica, Composition-based motion curves and the hidden-title-bar layout, and it reuses the existing ArcXWin code, which outweighs the Windows-only CI cost. | A | No; one argument flagged below |
| 3 | Tabs, spaces and profiles | **A: One WebView2 environment, a named profile per Wren profile** | The closest match to the Mac profile and private-tab model, with lower memory and no cold start on space switches. The shared process, ASCII names and uniform environment options are manageable in code. | A | No; two arguments flagged below |
| 4 | Command bar | **A: Custom overlay + implicit animations** | The only option that can reproduce the exact sizes, scrim, keyboard rules, pointer gating and 0.18-s animation. AutoSuggestBox cannot host a centred card with a scrim, or 32-pt grouped rows, without becoming a custom control anyway. | A | No |
| 5 | Data and persistence | **A: JSON + System.Text.Json source generation** | Matches the Mac's file layout, dirty-flag saves and import path with the least translation. It builds and tests on Linux CI with no native binary, and whole-file rewrites are acceptable at the spec's caps. | A | No; one note below |
| 6 | Passwords and import | **A: DPAPI + AesGcm** | The only option that serves both the password store and Chromium-family import with one crypto path. Credential Locker gains nothing on security and import would still need DPAPI. | A | No |
| 7 | Extras (Screen Time, Focus, AI, extensions) | **A: In-app implementation** | Matches the Mac on every Windows PC with the same Ollama/Anthropic back ends and keeps the logic testable on Linux CI. Option B depends on Copilot+ hardware, Limited Access Feature tokens and package identity. | A | No |

**Result: Haiku and I agree on all seven winners.** There is no strand where Haiku's pick conflicts with my judgment. Every winner is Option A.

That is partly by construction. Option A was usually the incumbent `ArcXWin` choice or the closer Mac match, and the options table says so. So the agreement is weaker evidence than it looks. The arguments below are where the reasoning still diverges.

## Flags: where Haiku's reasoning conflicts with mine, even though the winner matches

1. **Strand 2 (CI cost overstated).**
   - Haiku argued that every build and visual check on WinUI 3 is "slow and expensive" without a Windows machine.
   - In practice the repo already ships `ArcXWin` release zips built on GitHub-hosted `windows-latest` runners, which Microsoft documents as the standard WinUI 3 CI setup (https://learn.microsoft.com/windows/apps/package-and-deploy/ci-for-winui3).
   - The real gap is visual verification: Mica and pixel checks need a Windows runner taking screenshots, not a local machine.
   - **Treat it as a solvable CI task, not a cost argument.**

2. **Strand 3 (process isolation).**
   - Haiku said a shared browser process differs from the Mac because "each Space's tabs are isolated from the others' rendering".
   - The spec makes no such claim. WebKit renderers are per web view, and WebView2 renderers are also separate per site or WebView; only the browser process is shared (https://learn.microsoft.com/microsoft-edge/webview2/concepts/process-model).
   - The real risk is a browser-process crash taking down every space at once.
   - **Handle it with `ProcessFailed` recovery** that reloads views from saved state.

3. **Strand 3 (extensions conflict).**
   - Haiku said environment-wide options "conflict with the per-profile extension model".
   - They don't conflict. Only the on/off switch `AreBrowserExtensionsEnabled` is environment-wide. Installs are per profile through `CoreWebView2Profile.AddBrowserExtensionAsync` and persist per profile (https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2profile.addbrowserextensionasync).
   - **Turn the switch on once for the whole environment.**

4. **Strand 3 (profile deletion).**
   - Haiku is right that the Mac wipes a profile's data 2 s after deletion (§1.4). With named profiles, that cleanup is less trivial than deleting a folder.
   - **Prototype and test profile deletion early** (build step 4 below).

5. **Strand 5 (scale).**
   - Haiku accepted whole-file rewrites at the spec's caps: history up to 20,000 entries (`docs/mac-app-spec.md` §4.2 *History*), archive and Screen Time capped as listed in §4.9. I agree for v1.
   - **Keep `history.json` behind a repository interface** so it can move to SQLite later without touching the command bar.

6. **Strand 7 (idle detection).**
   - Haiku noted that the spec doesn't say how Windows detects idle and lock.
   - The plan:
     - Use Win32 `GetLastInputInfo` for the 300-s idle cutoff.
     - Use `WTSRegisterSessionNotification` for lock and unlock, standing in for the Mac's sleep/wake observers (§4 *Screen Time*).
   - Both are standard Win32 calls, made through P/Invoke from .NET.

7. **Strand 1 (content blocking).**
   - Haiku correctly pointed out that WebView2 has no `WKContentRuleList` equivalent.
   - The blocker must run through `WebResourceRequested` filtering, plus injected CSS for element hiding. `ArcXWin` today has the domain list but no CSS hiding (spec §6 item 33).
   - **Measure the per-request filtering cost** on heavy pages.

## Final stack

| Layer | Choice |
|---|---|
| Language and runtime | C# on .NET (current LTS), unpackaged x64 + ARM64 builds; MSIX optional later |
| UI framework | WinUI 3 (Windows App SDK) with Mica backdrop and custom title bar |
| Motion | `Microsoft.UI.Composition` implicit animations + CommunityToolkit `Implicit` animations, with shared resources for the Mac curves: `quick` 0.16 s, `standard` 0.22 s, `surface` 0.18 s, `space` 0.30 s, hover 0.12 s (§2.1) |
| Engine | WebView2 Evergreen; one `CoreWebView2Environment` with extensions enabled |
| Profiles and private tabs | One named `CoreWebView2Profile` per Wren profile, keyed by an ASCII-safe ID; private tabs use `IsInPrivateModeEnabled` |
| Sleeping tabs | `MemoryUsageTargetLevel.Low` + `TrySuspendAsync`, then the WebView is disposed after the Mac's 10-min rule, with a snapshot bitmap kept on screen (§4.4) |
| Command bar | Custom overlay control (scrim + card + `TextBox` + grouped `ListView`) |
| Persistence | Mac-identical JSON files under `%LocalAppData%\Wren\`, written with System.Text.Json source generation, 1.0-s debounce, atomic temp-file + replace, dirty flags (§4.3, §4.6) |
| Settings | `settings.json` mirroring every UserDefaults key in §4.7 |
| Passwords and import | DPAPI `ProtectedData` + `AesGcm` for `passwords.bin` and for Chromium-family import |
| AI | `Microsoft.Extensions.AI` `IChatClient`: an Ollama client (`127.0.0.1:11434`) and an Anthropic client; the API key is stored with DPAPI |
| Extensions | WebView2 extension API per profile; a self-drawn extensions button and menu |
| Screen Time and Focus | App-side timers (30-s tick), `GetLastInputInfo`, session-lock notifications, `screentime.json` |
| CI | GitHub Actions on `windows-latest`: `dotnet build` + `dotnet test`. Logic libraries (models, persistence, importers, ranking, citations) target plain `net8.0+` so they also test on `ubuntu-latest`. Screenshot checks against the Mac numbers run on the Windows runner. |

## Build order, one screen at a time

> **Superseded:** this order assumed reuse of `ArcXWin`. The from-scratch plan in [`windows-build-plan.md`](windows-build-plan.md) replaces it.

The order follows the priority of the gap list in spec §6. Each step ends with a side-by-side screenshot check against the Mac numbers in the cited sections. "Item N" refers to the numbered items in spec §6.

**Step 0 — Groundwork (no visible screen).**
- Split `ArcXWin` into a `Wren.Core` library (models, persistence, importers) and the `Wren.App` WinUI project. Rename the product to Wren.
- Port the design tokens, adding the four missing ones (`shadow`, `notification`, `privateTint`, `privateWash`) and fixing `ArcFloating` (§6.8).
- Add the animation curve resources.
- Move persistence to the Mac file set with a 1.0-s debounce and atomic writes (§4.3, §4.6).
- Switch to one environment with named profiles.

**Step 1 — Window frame.**
- Default size 1280 × 820, minimum 760 × 480, no title text, Mica.
- Content panel: radius 12, a shadow instead of the border, 8 inset (§2.2, §2.4; items 1 and 12).

**Step 2 — Sidebar toolbar and address pill.**
- Add the Stop and Extensions buttons and the 0.12-s hover.
- Pill: middle-truncated bare host, Copy link and Site controls in place of the star, a determinate inner progress fill (space colour at 18 %), and the Private and Zoom badges (§2.3, §2.6; items 2 and 3).

**Step 3 — Sidebar lists.**
- Space header with chevron menu.
- Pinned section: indent 12, a 20-pt divider slot, the empty hint.
- Today section with Tidy and Clear: Mac Tidy semantics, label fallbacks.
- Tab rows: selected shadow and stable-width weight, pinned-reset button, LoadArc (§2.3, §4.2 *Tidy*; items 5–8).

**Step 4 — Favorites as bookmarks, and tab lifecycle.**
- Change favorites from tabs to bookmark records, with the active match, unread dot, ring, 8 gap, odd-tile span and drop zones (items 4 and 22).
- Archive at start-up and on each sleep sweep (only while a window is visible), a reopen stack of 50, and the Mac close-selection rule (item 16).
- Test profile delete and wipe here.

**Step 5 — Space bar, tint and auto-hide.**
- Space bar: sliding selection plate, drop-target fill at 22 % with 1.12 scale, edge fades.
- Tint: a separate dark overlay and a 0.30-s crossfade.
- Auto-hide: a 6-px hot zone, immediate open, 200-ms close and the hold rules (§2.3, §3.1; items 9–11).

**Step 6 — Command bar.** Build the custom overlay to the §2.7 table: an 8 % scrim, 56-pt input, 32-pt rows, sections, scopes (⇧⌘A / ⇧⌘P / capture), trailing hints, the hover gate, and the 0.18-s animation (item 13).

**Step 7 — Start page.**
- Greeting 30.
- Search glyph and focus ring.
- Chips at 14 % with icons.
- Pinned-only destinations at 22 / 72 / 20.
- Recent rows: 30 high, one per host (§2.8; item 14).

**Step 8 — Peek and modifier-click.** Peek with a 16 % scrim, 40/24 inset, radius 16 and a full header; ⌘ / ⌘⇧ / ⇧-click routing (§2.5, §5.17; items 15 and 18).

**Step 9 — Private tabs.** InPrivate tabs, the Private sidebar section, the pill badge and the private start page (§2.3, §2.9; item 17).

**Step 10 — Settings window and shortcuts.**
- A separate Settings window with the 12 tabs of §1.13. Fill in General, Profiles, Privacy and Passwords now; leave the others as stubs that get filled in later steps.
- The full shortcut map and an app menu (§1.14; items 19 and 20).

**Step 11 — Content-area tools.**
- Find bar, Zoom badge and HUD with per-site zoom, PiP, Print and Save As.
- Split view with a draggable divider and pane headers (§2.4, §4.2; items 23 and 27–30).

**Step 12 — Library popover and downloads.** A 340-wide popover with Downloads | Archive, the progress ring on the Library button, and downloads saved with de-duplicated names (§2.3, §5.16; items 25 and 26).

**Step 13 — Passwords and site permissions.**
- The 280-wide save card.
- The styled autofill dropdown.
- A 60-s clipboard clear.
- Site permissions for the six kinds (§5.12–5.14; items 31 and 32).

**Step 14 — Context menus, space editor, icon picker, History window, import windows.** Covers items 21, 24, 34, 35 and 36. Add the Dia and ArcX importers and the sensitive-import sheet (§5.4, §5.19).

**Step 15 — Space-switch swipe animations** (§3.10; item 38).

**Step 16 — P3 modules**, each one screen at a time, in this order:
1. Updates (§5.1)
2. Welcome Tour (§5.2)
3. Extensions UI (§5.18)
4. Summarise (§5.7)
5. Copy Citation (§5.8)
6. Notes / Reading Queue / Capture / Sessions (§5.6)
7. Screen Time, Focus and limits, with the interruption screen and status pills (§1.11, §2.11)
8. Morning Briefing (§5.5)
9. Proxy (§5.10)
10. Developer panel (§5.11)
11. Tab Memory (§5.21)
