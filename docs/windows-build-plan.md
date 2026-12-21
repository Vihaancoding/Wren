# Wren for Windows: build plan from scratch

This plan builds the Windows version of Wren as a new codebase.

- **Starting point.** The plan assumes `ArcXWin/` does not exist. No code, XAML or file formats are carried over from it. It is only a place to look up what went wrong.
- **What to match.** The target is the Mac app as specified in [`mac-app-spec.md`](mac-app-spec.md). All section numbers (§) refer to that document.
- **Technology.** The technology choices come from [`windows-decisions.md`](windows-decisions.md).

## 1. Does the stack still hold without ArcXWin?

Yes. Three of the seven choices in `windows-decisions.md` leaned partly on reusing ArcXWin: WinUI 3, the WebView2 engine, and DPAPI for passwords. With nothing to reuse, those three were checked again:

- **WinUI 3 vs Avalonia.**
  - Avalonia's advantage grows a little now: it can build on Linux, and there is no existing code to lose.
  - WinUI 3 still wins on the things the Mac spec needs:
    - native Mica and Acrylic (§2.1–2.2);
    - Composition animations for the Mac curves;
    - a custom title bar;
    - direct hosting of the WebView2 control. Avalonia's WebView is an extra layer with less reach into profiles and extensions.
  - The plan keeps the CI advantage anyway by putting all logic in a plain .NET library that builds and tests on Linux (§3 below).
- **WebView2.** This was chosen on its merits (sandbox, profiles, extensions API, WinUI 3 control), not on reuse. Unchanged.
- **DPAPI + AES-GCM for passwords.** This was chosen because the same crypto path also serves Chromium import. Unchanged.

**Final stack**

| Layer | Choice |
|---|---|
| Language and runtime | C# on .NET 10 (LTS) |
| UI | WinUI 3 (Windows App SDK, stable channel) and CommunityToolkit.Mvvm |
| Motion | Composition implicit animations and CommunityToolkit animations |
| Web engine | WebView2 Evergreen |
| Storage | JSON files, Mac-compatible, written with System.Text.Json source generation |
| Secrets | DPAPI + AES-GCM |
| AI | Microsoft.Extensions.AI: an Ollama client and an Anthropic client |
| Tests | xUnit for logic; FlaUI UI tests with screenshot checks on a Windows runner |

## 2. Lessons that shape the architecture

The current port is described as very buggy. The plan prevents the usual causes by design, not by later fixes:

| Rule | Why it exists |
|---|---|
| **One source of truth.** A single `BrowserStore` on the UI thread owns all spaces, tabs, profiles and selection, mirroring the Mac's single `@MainActor BrowserState` (§4.2). Views only read it and send commands to it. | Prevents state that differs between the sidebar, the command bar and the web view. |
| **No logic in code-behind.** XAML pages bind to view models. View models call `BrowserStore` commands. | Makes behaviour testable without a window. |
| **The engine sits behind an interface.** `ITabEngine` / `IWebSurface` wrap WebView2. `Wren.Core` never references WebView2. | Lets every tab-lifecycle rule be unit-tested with a fake engine on Linux. |
| **One owner per WebView.** A `TabHost` creates, attaches, detaches, suspends and disposes each WebView2. Nothing else touches its lifecycle. | WebView lifetime and event leaks are the most common WebView2 bugs. |
| **All time goes through an `IClock`.** This covers sleep after 10 min (§4.4), archive after 12 h (§4.2 *Archive*), the save debounce of 1.0 s (§4.2 *Saving*), the Screen Time tick of 30 s and every other timer in §4.9. | Timers can then be tested in milliseconds and never race. |
| **Atomic, debounced writes.** Write a temp file, then replace the real one. Each file has a dirty flag. A synchronous flush runs on exit (§4.2 *Saving*). | Prevents corrupt or partial session files. |
| **Crash recovery.** Handle `ProcessFailed` by restoring views from saved state, with snapshot placeholders. | One renderer or browser crash must not lose tabs. |
| **Numbers live in one tokens file.** Every size, colour, radius and duration in §2.1 is a named resource. Views never contain literal numbers. | Makes "match the Mac" checkable and fixable in one place. |
| **Screen-by-screen acceptance.** Each screen is done only when its spec numbers pass a screenshot check (§5). | Stops half-finished screens from piling up. |

## 3. Solution layout

```
Wren.Windows.sln
  src/
    Wren.Core/              net10.0, no Windows refs: models (§4.1), BrowserStore + rules (§4.2),
                            persistence (§4.3, §4.6, §4.7), command-bar ranking (§3.6), Tidy/archive/sleep
                            rules (§4.2, §4.4), importers' parsing (§5.19), citations (§5.8),
                            Screen Time/Focus/limits logic (§1.11), AI prompt building (§5.7)
    Wren.Platform/          net10.0-windows: WebView2 TabHost, profiles, DPAPI/AES-GCM, Win32 idle and
                            session-lock, file dialogs, notifications, clipboard, Mica helpers
    Wren.App/               WinUI 3 app: Tokens.xaml (§2.1), Motion.xaml (curves), views, view models
  tests/
    Wren.Core.Tests/        xUnit, runs on ubuntu-latest and windows-latest
    Wren.Platform.Tests/    xUnit, windows-latest only
    Wren.UITests/           FlaUI + screenshot checks, windows-latest only
  fixtures/mac/             sample session.json, history.json, ... exported from the Mac app (§4.6)
  .github/workflows/        core.yml (Linux), windows.yml (build, test, package)
```

## 4. CI without a Windows machine

| Workflow | Runner | Runs | Gate |
|---|---|---|---|
| `core.yml` | `ubuntu-latest` | `dotnet test tests/Wren.Core.Tests` | Every push. This is the fast feedback loop. |
| `windows.yml` | `windows-latest` | x64 and ARM64 build of `Wren.App`; Platform tests; UI tests with screenshots uploaded as artifacts; unpackaged zip | Every pull request and the release branch |
| `release.yml` | `windows-latest` | Signed zip plus `.sha256`, published as a GitHub release, the format the updater reads (§5.1) | Tags |

- **Day-to-day work.** All feature logic is written and tested in `Wren.Core` on any OS. Only the view and platform layers need the Windows runner.
- **Visual review.** Screenshots in light and dark mode, at 100 % and 150 % scale, are attached to every pull request. Visual review happens there, with no Windows machine.

## 5. Definition of done for every screen

1. Every size, colour, font, radius, shadow and SF Symbol mapping in the cited spec section comes from the tokens file and matches the spec.
2. Hover, press, focus and drag states match §3, including durations and curves.
3. Every keyboard path in §1.14 and §3 for that screen works. Mac ⌘ maps to Ctrl and ⌥ to Alt. Mac ⌃1–9 maps to Ctrl+Alt+1–9, because Ctrl+1–9 already selects tabs.
4. Light mode, dark mode, 100 % and 150 % scale, and Reduce Motion (via Windows "Animation effects" off) are all covered.
5. Unit tests cover the screen's rules in `Wren.Core`. A UI test opens the screen and stores a screenshot.
6. Empty states and error text match the spec word for word.

## 6. Milestones and build order

Sizes are relative: S is a few days, M is about one to two weeks, L is two weeks or more, for one developer.

### Phase A: foundations (no user-visible screens)

**A1. Repo, CI and tokens** (S)
- Create the solution layout and the three workflows.
- Write `Tokens.xaml` from §2.1, including:
  - every light and dark colour;
  - the `shadow`, `notification`, `privateTint` and `privateWash` tokens;
  - radii and spacing.
- Write `Motion.xaml` with `quick` 0.16 s, `standard` 0.22 s, `surface` 0.18 s, `space` 0.30 s, hover 0.12 s and the easing curves.
- Write the SF Symbol → Segoe Fluent Icons map.

**A2. Core model and persistence** (M)
- Port the models from §4.1: `BrowserTab` runtime state, `Space`, `Profile` and the records.
- Write the JSON files exactly as listed in §4.6 to `%LocalAppData%\Wren\`, using the Mac encodings: dates as seconds since 2001-01-01, data as base64.
- Write `settings.json` with every key in §4.7 and its default.
- Implement the debounce, dirty flags and atomic writes.
- Done when: the Mac fixture files load and save back byte-equivalent, and restore matches §4.2 *Start-up*, including the empty-session "Default" profile and "Personal" space.

**A3. BrowserStore rules** (M)
- Implement these engine-agnostic commands, each with tests:
  - open, close, select;
  - pin and unpin, back to pinned URL;
  - folders;
  - move to space;
  - reopen stack, max 50;
  - archive at start-up and on every sleep sweep (TabSleepManager.swift:84-86) with the 12 h / 24 h / 7 d / 30 d / never choices;
  - Tidy (duplicates, then group by site);
  - sleep eligibility (§4.4 exemptions: visible tab, split partner, audio, downloads);
  - history caps (20,000 entries, 60-s merge) and bookmarks.
- Use the rules in §4.2 and §4.4 for all of them.

**A4. Engine host** (M)
- One `CoreWebView2Environment` with extensions enabled.
- One named profile per Wren profile, keyed by an ASCII-safe ID.
- InPrivate controllers for private tabs.
- `TabHost` lifecycle: create, attach, detach, `TrySuspendAsync`, dispose, and a snapshot bitmap before sleeping.
- `ProcessFailed` recovery.
- Navigation, title, favicon, audio and progress events feed `BrowserStore`.
- Done when: a test window can open 50 tabs, sleep and wake them, crash a renderer and recover, with no leaked WebViews.

### Phase B: the main window, one screen at a time

| Step | Screen | Spec | Size | Done when, in addition to §5 |
|---|---|---|---|---|
| B1 | **Window frame and content panel**: 1280 × 820, min 760 × 480; custom title bar with no title text; Mica; content panel inset 8, radius 12, shadow radius 3 / y 1, no border | §2.2, §2.4 | S | The window drags from the toolbar row; resize keeps the panel insets |
| B2 | **Sidebar shell and toolbar row**: sidebar resizable and persisted; row 40 high; toggle, Back, Forward, Reload/Stop, Extensions; 28 × 28 buttons, 0.12-s hover | §2.3, §3.1 | S | Reload swaps to Stop while loading; disabled states correct |
| B3 | **Address pill**: 34 high, radius 10; middle-truncated bare host; empty state with glyph; Private and Zoom badges; Copy link; Site controls menu; inner progress fill at 18 % | §2.3, §2.6, §3.3 | M | The progress fill follows real progress with the 0.22-s animation |
| B4 | **Tab list**: space header with chevron menu; pinned section with folders (indent 12); 20-pt divider; Today section with New Tab, Tidy/Clear width fallbacks and feedback text; tab rows 36 high with the selected shadow, stable-width title, pinned-reset button, LoadArc and trailing marks; 2-pt row gap | §2.3, §3.2 | L | Selection never shifts the title; Tidy matches §4.2 on fixture data |
| B5 | **Favorites grid**: bookmark-backed tiles 44 high in 2 columns, gap 8; odd last tile spans the row; height cap; live active match with ring; unread dot from "(N)" titles | §2.3, §3.4 | M | A favorite never shows up as a tab and never appears in the archive |
| B6 | **Context menus**: tab, private tab, favorite tile and site-controls menus, in the exact order and with the exact icons and disabled rules | §3.3 | M | Every menu item maps to a tested `BrowserStore` command |
| B7 | **Drag and drop**: reorder; pin via the divider; favorites insertion capsule; drop zones with dashed outlines; drop onto a space; rejection of private tabs | §3.9 | L | All drop targets and indicators from §3.9 |
| B8 | **Space bar and spaces**: Library, Proxy and "+" buttons; strip with edge fades and auto-centre; sliding selection plate (0.30 s); drop target at 22 % with 1.12 scale; space editor sheet 400 wide with the icon grid and emoji field | §2.3, §3.5 | M | Creating a space uses the next palette colour and icon; delete is disabled with one space |
| B9 | **Space tint and switching**: wash gradient with a separate dark overlay; 0.30-s crossfade; swipe between spaces (6-pt threshold, 1.3× axis rule, spring settle); Ctrl+Alt+1–9 and next/previous space shortcuts | §2.1, §3.10 | M | A touchpad swipe and the keys both animate as specified |
| B10 | **Auto-hide sidebar**: 6-px hot zone, immediate open, 200-ms close, hold rules (menus, resize, command bar, sheets), "Keep Sidebar Open" | §2.2, §3.1, §5.9 | S | The overlay never closes while a menu is open |
| B11 | **Command bar**: 8 % scrim; card max 640, 96 from the top, radius 16, shadow 24/8; 56-pt input with glyph and clear button; 32-pt rows; sections; four modes (all, tab search, space switcher, "+" capture); trailing verbs and hints; hover gate; 0.18-s animation | §1.6, §2.7, §3.6 | L | The §3.6 ranking and de-duplication tests pass in Core |
| B12 | **Start page**: greeting 30; search 46 high with focus ring; space chips at 14 %; destinations 52/22/72/20; Recent rows 30 high, one per host | §2.8 | S | Greeting hours and empty states match |
| B13 | **Peek and link routing**: scrim 16 %; inset 40/24; radius 16; header 40 high; Ctrl-click / Ctrl+Shift-click / Shift-click routing; sized pop-ups open in Peek | §2.5, §3.7, §5.17 | M | Every row of the §5.17 routing table is covered by a test |
| B14 | **Private tabs**: Private section, pill badge, private start page, Close All | §2.3, §2.9, §4.2 *Private tabs* | S | No private data on disk after the last private tab closes |
| B15 | **Load indicators and snapshots**: LoadingBar, LoadArc, snapshot fade 0.2 s; §4.5 show and hide delays | §2.6, §4.5 | S | No flicker on fast loads |
| B16 | **Content tools**: Find bar; Zoom badge and HUD with per-site zoom; PiP; Print; Export PDF; Save Page As (MHTML through the DevTools `Page.captureSnapshot` call stands in for `.webarchive`) | §2.4, §4.2 *Zoom/Print/Find/PiP* | M | Zoom persists per site; private tabs store nothing |
| B17 | **Split view**: draggable 1-pt divider, minimum pane 160, 32-pt pane headers, focus on click | §2.4 | M | Closing either side restores a single pane |
| B18 | **Notice toast and sheets**: toast with fade and 6-pt rise (0.16 s); notes and session-name sheets | §2.10 | S | |
| B19 | **Menu bar and full shortcut map**: every item in §1.14, with Windows mappings | §1.14 | M | Shortcuts work while focus is inside a web page |

### Phase C: secondary windows and features

| Step | Screen / feature | Spec | Size |
|---|---|---|---|
| C1 | **Settings window**, 12 tabs. Fill in General, Profiles and Privacy first; each other tab is filled in when its feature lands | §1.13 | M |
| C2 | **Library popover**: 340 wide, Downloads / Archive, 260-high body, rows, empty states; **download manager**: ~/Downloads, "name 2.ext" de-duplication, progress ring and drop-in arrow on the Library button | §2.3, §5.16 | M |
| C3 | **Passwords**: DPAPI store; save/update card 280 wide; autofill dropdown with the §5.14 CSS; manager in Settings; 60-s clipboard clear; never-save list | §5.13, §5.14 | M |
| C4 | **Site permissions**: six kinds, `sitepermissions.json`, site-controls menu and Settings → Privacy | §5.12 | S |
| C5 | **Content blocker**: the 77-domain third-party list through `WebResourceRequested`; CSS element hiding; per-site exceptions | §5.15 | S |
| C6 | **Tab icon picker** (emoji and symbols) for tabs and favorites | §2.13 | S |
| C7 | **History and Bookmarks window**: 680 × 560, 600-row cap | §5.3 | S |
| C8 | **Import windows**: Arc, Dia, old ArcX and Chromium browsers; sensitive-import sheet 500 wide; not-importable lists | §1.10, §5.4, §5.19 | L |
| C9 | **Updates**: GitHub `releases/latest`, `.sha256` check, signed package, at most once per 24 h, 5 s after launch | §5.1 | M |
| C10 | **Welcome Tour**: card 340 wide, first run only | §5.2 | S |

### Phase D: extras

| Step | Feature | Spec | Size |
|---|---|---|---|
| D1 | **Extensions**: per-profile install with a confirmation text; toolbar button and menu drawn by the app (WebView2 hosts no extension UI) | §1.8, §5.18 | M |
| D2 | **Summarise This Page**: panel 300 wide; Ollama `127.0.0.1:11434` (5-s / 120-s timeouts) or Anthropic `/v1/messages` (max_tokens 4000, 60 s); key in DPAPI; cache of 50 | §1.12, §5.7 | M |
| D3 | **Copy Citation**: MLA 9, APA 7, Harvard | §5.8 | S |
| D4 | **Notes, Reading Queue, Quick Capture, Sessions**: `workspace.json` | §5.6 | M |
| D5 | **Screen Time, Focus, usage limits, interruption screen, status pills**: 30-s tick, 300-s idle (`GetLastInputInfo`), lock and unlock events, 90-day `screentime.json`, warning window `min(600 s, 20 %)` | §1.11, §2.11, §4 *Screen Time* | L |
| D6 | **Morning Briefing**: HUD design, panels 01–07, wide layout from 720, max 1240 | §5.5 | L |
| D7 | **Proxy**: space-bar button with status dot; Settings tab | §5.10 | S |
| D8 | **Developer panel**: 220 high, viewport presets, DevTools | §5.11 | M |
| D9 | **Tab Memory debug window**: 760 × 480 | §5.21 | S |

### Phase E: release hardening

- **E1. Performance budget.**
  - Cold start under 1.5 s to the first painted window.
  - 50 tabs with 40 asleep stay under 1.5 GB working set, using `MemoryUsageTargetLevel.Low` and suspend.
  - An idle Screen Time tick costs under 1 % CPU.
  - Measure all of these on the Windows runner and fail the build on regressions.
- **E2. Accessibility.** UI Automation names on every control, keyboard-only walkthroughs of every screen, and high-contrast checks.
- **E3. Data safety.** Kill-during-save tests, a corrupt-file fallback to the previous good file, and import of Mac data fixtures.
- **E4. Packaging.** Unpackaged signed zip for x64 and ARM64 first. MSIX is optional later and is needed only if Windows AI APIs are ever adopted.

## 7. First usable build

Phases A and B1–B5, plus B10, B11, B12 and B19, make a browser that matches the Mac's first-minute experience:
- window and sidebar;
- tabs, pinned tabs and favorites;
- spaces and auto-hide;
- command bar and start page;
- shortcuts.

Ship that to testers before the rest of Phase B. Collect bug reports against the spec section numbers.

## 8. Risks

| Risk | Mitigation |
|---|---|
| A browser-process crash takes down every space, because all profiles share one process | `ProcessFailed` recovery restores from saved state (A4); state is saved after every change (1.0 s debounce) |
| WebView2 runtime updates change behaviour | Pin a minimum runtime version; run the UI tests nightly against the current Evergreen runtime |
| The content blocker slows heavy pages | Build a host set once per profile; measure in E1 |
| Pixel matching to the Mac drifts | Every number comes from the tokens file; pull requests show screenshots; definition of done (§5) |
| Deleting a profile leaves data behind | A4 includes a delete-and-wipe test matching the Mac's 2-s wipe (§1.4) |
| WinUI 3 tooling needs Windows | Logic stays in `Wren.Core` (Linux CI); only views need the Windows runner |
