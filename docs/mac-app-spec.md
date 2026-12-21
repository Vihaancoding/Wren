# Wren (formerly ArcX) for macOS — complete app specification

This is a reference for building a pixel- and behaviour-matched Windows port. It was written by reading the Swift source, not the docs.

## How to read this document

**Which code this describes.** The macOS app was renamed **ArcX → Wren**. On the current branch the app lives in `Wren/` (about 24,300 lines of Swift; bundle id `local.wren.browser`, `project.yml:71`). There is no `ArcX/` folder on this branch. An older, diverged copy named `ArcX/` and the WinUI 3 port `ArcXWin/` exist only on branch `origin/m14/wonderful-einstein-i60grp`. This spec describes the current app (`Wren/`). The gap list in §6 compares it with `ArcXWin/` from that branch. The few features that exist only in the old `ArcX/` copy are listed at the end of this section.

**Citations.**
- Every path is relative to `Wren/` unless it starts with `ArcXWin/` or `project.yml`.
- `File.swift:120-140` means those lines.
- A bare `:120` means the same file as the closest file named before it, in the same bullet or under the same heading.
- In §4.2 a bare `:N` means `State/BrowserState.swift`.

**Units and platform mapping.**
- Sizes are macOS points. 1 pt = 1 WinUI effective pixel at 100 % scaling.
- Colors are sRGB. `white x` means a grey with R = G = B = x (0–1); `@ n %` is alpha.
- Keys: ⌘ → Ctrl, ⌥ → Alt, ⇧ → Shift, ⌃ → Ctrl. Where ⌃ collides with ⌘ (⌃1–9 for Spaces vs ⌘1–9 for tabs), use Ctrl+Alt.
- SF Symbol names are given verbatim. Map them to Segoe Fluent Icons; `ArcXWin/Views/Ui.cs:54-65` has a partial mapping.
- SwiftUI `easeOut` = cubic-bezier(0, 0, 0.58, 1). `easeInOut` = cubic-bezier(0.42, 0, 0.58, 1).

**Engine mapping.**

| macOS | Windows |
|---|---|
| WKWebView | WebView2 |
| `WKWebsiteDataStore(forIdentifier: profile UUID)` | one WebView2 user-data folder per profile |
| non-persistent store for private tabs | an InPrivate WebView2 profile |
| Keychain | Windows Credential Manager, or DPAPI |
| UserDefaults | a `settings.json` |
| NSVisualEffectView `.sidebar` | Mica |

**Features only in the old `ArcX/` copy** (on `origin/m14/wonderful-einstein-i60grp`, gone from `Wren/`):
- **Site Gate**: a speed bump page for chosen sites. It has three ways through: wait, finish a task, or convince a "judge". The judge is rule-based or an OpenAI-style chat API (Groq/OpenRouter/OpenAI/Ollama). See `ArcX/Support/SiteGate.swift`, `ArcX/Views/GateView.swift`, `ArcX/Support/ReasonJudge.swift`.
- **Ollama manager**: checks Ollama, downloads and unloads the Llama model with progress. See `ArcX/Support/OllamaManager.swift`.
- **Smart Tidy**: groups tabs into topics with the model. See `ArcX/Support/TextAssistant.swift`.
- **ArcX's own passkey authenticator**: Secure Enclave keys. See `ArcX/Web/PasskeyManager.swift`, `ArcX/Web/PasskeyStore.swift`.
- **Briefing insights**: see `ArcX/Support/BriefingInsights.swift`.

Wren replaced the summary/citation part of `ArcX/State/BrowserState+Reading.swift` with the features in §5.7–5.8. The rest is not in Wren and is not specified further here.

## Contents

1. Functionality: feature index (§1.1–1.12), Settings (§1.13), menus and shortcuts (§1.14)
2. UI: design tokens and every view's layout, sizes, colors, fonts, icons
3. UX: interactions, animations, drag and drop, focus, state transitions
4. Operation: data models, central state and lifecycle, persistence, sleep rules, timers, networking
5. Feature modules in detail: Updates, Welcome Tour, History window, Import, Morning Briefing, Notes/Queue/Capture/Sessions, Summaries, Citations, Proxy, Developer panel, Permissions, Passwords, Content blocking, Downloads, Web view behaviour, Extensions, Importers, small behaviours, windows
6. Prioritized gap list against `ArcXWin/` (WinUI 3)

---

# 1. Functionality

Each item gives the exact user-facing behavior in brief, with the main code location. Details follow in the sections named.

## 1.1 Window and sidebar
- **Window.**
  - One main browser window: default 1280 × 820, minimum 760 × 480 (`App/WrenApp.swift:10-20`).
  - Closing it does not quit the app (`App/WrenApp.swift:74-76`).
  - Layout: a vertical sidebar on the left, and the page on a rounded panel inset 8 pt (§2.2).
- **Sidebar contents, top to bottom** (§2.3):
  - toolbar (sidebar toggle, back, forward, reload, extensions);
  - the URL "pill", which is the only address bar;
  - a 2-column favorites grid;
  - pinned tabs, with folders;
  - a divider;
  - "Today" tabs with Tidy and Clear;
  - New Tab;
  - the Space bar (Library, Spaces, +).
- **Sidebar width.** Width 264 by default, resizable from 224 to 420, never more than 40 % of the window. Below a window width of 720 the sidebar never docks (§2.2).
- **Hiding and auto-hide.** ⌘S hides or shows the sidebar. While hidden, a 6-pt hot zone at the left edge reveals it as a floating overlay. The overlay closes 200 ms after the pointer leaves, unless a menu, popover or sheet it owns is open (§3.1; `Views/SidebarHold.swift:6-23`).

## 1.2 Tabs
- **Opening.**
  - A new tab is inserted at the top of Today.
  - Links that open new windows become tabs.
  - ⌘-click opens a background tab; ⌘⇧-click opens a selected tab (`Web/WebViewRepresentable.swift:244-248`).
- **Closing and reopening.**
  - ⌘W closes a Today tab. On a pinned tab, ⌘W *unloads* it and resets it to its pinned URL (§4.2 "Tab lifecycle").
  - ⇧⌘T reopens up to 50 closed tabs at their old position (§4.2).
- **Tab actions.** Rename (max 200 chars), custom icon (emoji or SF Symbol with a tint, §2.13), duplicate, copy link, move to Space (§3.3).
- **Selecting.** ⌘1–8 select tab N and ⌘9 selects the last tab. ⇧⌘] / ⇧⌘[ and ⌃Tab / ⌃⇧Tab move to the next or previous tab, wrapping (§1.14).
- **Private tabs.**
  - ⇧⌘N opens one in the current Space's "Private" group.
  - All private tabs share one non-persistent store, which is erased with the last private tab.
  - Private tabs are never archived, never kept in history, never sleep, can't be pinned, favorited or moved, and get no extensions or password saving (§4.2 "Private tabs").

## 1.3 Pinned tabs, folders and favorites
- **Pinned tabs.**
  - Pinned tabs stay above the divider and remember their **pinned URL**. "Back to Pinned URL" (⌥⌘R) and "Set Pinned URL to This Page" manage it.
  - ⌘D toggles pin.
  - Links from a pinned tab to another site open in **Peek** (default on, `State/BrowserState.swift:2096-2101`).
- **Folders.** Folders group pinned tabs. They are collapsible, and the collapsed state is stored per Space in `collapsedFolders.<uuid>` (§2.3, §3.2).
- **Favorites.**
  - Favorites are per-Space bookmarks shown as 44-pt tiles in 2 columns. They are not tabs: closing never archives them (§2.3 "Favorites grid", §3.4).
  - The tile for the current page gets a 1-pt ring. Matching ignores scheme, `www.`, trailing slash, fragment and query order (`Support/FavoriteMatch.swift:1-11`).

## 1.4 Spaces and profiles
- **Spaces.**
  - Each Space has a name, a color (8-color palette), an icon (12 defaults) and a **profile**.
  - The sidebar and window are washed with the Space color (§2.1 "Space tint").
  - Switch with the Space bar, ⌃1–9, ⌥⌘← / ⌥⌘→ (no wrap), ⇧⌘P (Space picker), or a two-finger swipe over the sidebar (§3.10).
- **Profiles.**
  - A profile is a separate website data store (cookies, logins, storage) and a separate history.
  - Several Spaces can share one profile.
  - Changing a Space's profile reloads its tabs (§4.2 "Spaces and profiles").
- **Deleting.** Deleting a Space requires at least 2 Spaces. Deleting a profile requires that no Space uses it; its data is removed 2 s later (§4.2).

## 1.5 Sleeping, archive and tidy
- **Sleeping.**
  - Background tabs sleep after 10 min by default (choices: 0 = never, or a number of minutes). The web view is freed and a 700-px JPEG snapshot is shown on wake (§4.4, §4.2 "Sleeping").
  - A tab never sleeps while it is visible, private, downloading, capturing, full screen, playing media, or in PiP.
- **Archive.**
  - Today tabs unused for 12 h (choices 12 h / 24 h / 7 d / 30 d / never) move to the **Archive** when the app starts and on each sleep sweep while a window is visible (§4.4). Closed, tidied and cleared tabs go there too. It keeps up to 2000 entries (§4.2 "Archive").
  - Restore from the Library popover, the History window "Archived" tab, the Briefing, or ⇧⌘T.
- **Tidy and Clear.**
  - **Tidy** archives duplicate Today tabs and groups the rest by site. Feedback is shown for 2.5 s (§4.2 "Tidy").
  - **Clear** closes all Today tabs into the Archive (§3.2).

## 1.6 Command bar
- **Opening.**
  - ⌘T opens it in new-tab mode, as a toggle. ⌘L / ⌘K open it for the current tab, prefilled with the URL.
  - ⇧⌘A opens it scoped to tab search; ⇧⌘P scoped to Spaces (§2.7, §3.6).
- **Results.** Sections: Go to · Search the Web · Open Tabs · Favorites · Spaces · Bookmarks · History · Actions · Quick Capture · Notes · Reading Queue · Captured (§2.7). Every command in the app is listed under Actions (§3.6).
- **Prefixes.** A leading `+` turns the text into a Quick Capture (§5.6).
- **Input.** Keyboard-driven. The mouse hover only counts after the pointer moves > 3 pt and > 0.25 s after a key press (§3.6).

## 1.7 Split view, Peek, zoom, find, PiP, print
- **Split view.** ⌃⇧= opens two tabs side by side within the current Space. Selecting the partner swaps panes (§4.2 "Split view", §2.4).
- **Peek.**
  - ⇧-click a link, use "Open Link in Peek", follow a cross-site link from a pinned tab, or open a sized popup (e.g. "Sign in with…").
  - It is a floating page over a 16 % scrim. Esc closes it; ⌘O keeps it as a tab (§2.5, §3.7, §4.2 "Peek").
- **Zoom.** ⌘= / ⌘- / ⌘0 step through 50–300 % and are remembered per site. A zoom HUD hides after 1.8 s (§4.2 "Zoom").
- **Find.** ⌘F / ⌘G / ⇧⌘G (§4.2 "Find").
- **Picture in Picture.** ⌥⌘P. Auto-PiP happens when leaving a tab whose video is playing with sound (default on) (§4.2 "Picture in Picture").
- **Print and save.** Print ⌘P, Export as PDF, Save Page As (`.webarchive`) (§4.2 "Print / PDF / Save").

## 1.8 Extensions
- **Engine.** Safari's WebKit web-extension engine, macOS 15.4+. Install from an unpacked folder, a .zip, a .crx, or an app that contains a Safari extension. A confirmation lists the permissions (§5.18).
- **Toolbar.** A puzzle-piece toolbar menu appears once one extension is installed. Popups open as popovers. Extensions never see private tabs (§5.18; `Views/ExtensionsViews.swift:6-52`).

## 1.9 Passwords, permissions, privacy
- **Passwords.**
  - Saved to the macOS login Keychain on sign-in, through a "Save password?" card (§5.13).
  - Filled from a dropdown under the focused field (§5.14).
  - Managed in Settings › Passwords. Copied passwords are cleared from the clipboard after 60 s (§1.13).
- **Site permissions.** Camera, microphone, location, notifications, screen sharing and clipboard. The prompt has "Remember my choice". Choices are stored per profile and origin, and edited from the sidebar site controls popover (§5.12).
- **Content blocking.** 77 ad and tracker domains are blocked as third-party loads, plus CSS hiding of common ad slots. On by default (§5.15).
- **Proxy.** SOCKS5 or HTTP CONNECT for all profiles and private tabs, set in Settings › Proxy (§5.10).

## 1.10 Import
- **Arc.** Spaces, pinned tabs, folders, favorites, open tabs, bookmarks, history. Optionally passwords and cookies through Arc's Keychain key, or passwords from CSV.
- **Dia.** Bookmarks, history, and optionally passwords and cookies.
- **ArcX** (this app's old data). Spaces, tabs, bookmarks, history, passwords, cookies.

Each source has its own window (§5.4, §5.19).

## 1.11 Screen Time, Focus, Morning Briefing
- **Screen Time.**
  - Counts time per site per day, only while Wren is frontmost, the window is visible, the Mac is awake and the user is not idle (< 5 min idle).
  - Has a daily goal with a notification, a daily limit and per-site limits, and a calm interruption page with "Continue for 15 minutes".
  - Data is kept 90 days (§1.13 "Screen Time", §4 "Screen Time / Focus / Limits", §2.11).
- **Focus.** Sessions of 25 min, 50 min, or until stopped. They replace blocked sites with an interruption page (a site can be allowed for 10 min) and hold back site notifications (§1.13 "Focus").
- **Morning Briefing** (⇧⌘B). A dark full-window dashboard, optionally shown on the first launch of each day:
  - clock and tiles;
  - priorities (up to 3) and items needing attention;
  - Continue (recent Spaces, tabs, archive, saved sessions);
  - Focus;
  - Reading Queue;
  - Your Day (Calendar and Reminders, opt-in);
  - notes on open pages;
  - RSS/Atom feed (§5.5).

## 1.12 AI features and research tools
- **Summarise This Page** (⌥⌘S).
  - Three bullet points made by Ollama on this Mac by default (`http://127.0.0.1:11434`, auto-picks a Llama model).
  - Anthropic is used only if turned on *and* given a key (default model `claude-haiku-5-5`). Results are cached in memory, and never for private tabs (§5.7).
- **Copy Citation** (⌥⌘C). MLA 9, APA 7 or Harvard from page metadata, copied as rich text (§5.8).
- **Notes, Reading Queue, Quick Capture, saved sessions, duplicate-tab cleanup.** See §5.6.
- **Developer Mode** (on by default). Web Inspector and a docked developer panel: Navigation log, Console, Source, Viewport presets (§5.11).

## 1.13 Settings window (`Views/SettingsView.swift`)

Standard macOS Settings window, **560 × 560**, a toolbar of 12 tabs (`:4-33`): General (`gearshape`), Profiles (`person.2`), Privacy (`hand.raised`), Proxy (`network`), Extensions (`puzzlepiece.extension`), Import (`square.and.arrow.down`), Passwords (`key`), Screen Time (`hourglass`), Focus (`scope`), Briefing (`sun.horizon`), Summaries (`list.bullet.rectangle`), Developer (`hammer`). Each pane is a grouped `Form` (sections with captions in `.caption` secondary text). **Windows:** a `NavigationView` with the same 12 items in the left pane.

**General** (`:36-124`)
* *Tab sleeping*: "Put background tabs to sleep after" — 1 minute, 5 minutes, **10 minutes** (default), 15 minutes, 30 minutes, 1 hour, 2 hours, Never; caption about what sleeping keeps and the exemptions; "Open Tab Memory Debug View" button. Changing it reschedules the sleep timer.
* *Default browser* (`:127-156`): `checkmark.circle.fill` green "Wren is your default browser." or `globe` "Open links from other apps in Wren." + "Make Wren Default"; on failure "macOS didn’t change it. You can also pick Wren in System Settings › Desktop & Dock › Default web browser." Re-checked when the app becomes active.
* *Search*: "Search engine" picker (`SearchEngine.allCases`, default Google).
* *Today tabs*: "Archive unused Today tabs after" 12 hours / 24 hours / 7 days / 30 days / Never; caption "Pinned tabs are never archived. Archived tabs are kept in the Library (the archive button at the bottom of the sidebar) and under History › Archived, where you can reopen them."
* *Peek*: toggle "Open links from pinned tabs to other sites in Peek" (default on); caption "⇧-click any link, or right-click › Open Link in Peek, to preview it over the current page. Sign-in popups also open in a Peek. Press Esc to close it or ⌘O to keep it as a tab."
* *Picture in Picture*: toggle "Automatically float videos when switching tabs" (default on).
* *Appearance*: "Sidebar width" slider 224…420 with "Thin"/"Wide" labels + "Reset" (disabled at 264); captions about dragging the edge and two-finger swiping.
* *Updates* section (`UpdateSettingsSection`).

**Profiles** (`:216-358`): header "Profiles" + "New Profile…" (`plus`). Row: `person.crop.circle` 18 pt; name + "Current" badge (caption2 semibold); "Used by A, B" / "Not used by any space"; "Rename…" borderless; trash (disabled when in use or last, with an explaining tooltip). Footer explains profiles. Name sheet width 340, padding 22: "New Profile"/"Rename Profile", "Profile name" field, Cancel / Create|Rename. Delete alert: "Delete the profile “X”?" / "Its cookies, logins, website data and history will be removed. This can’t be undone."

**Privacy** (`:158-212`): *Content blocking* toggle "Block common ads and trackers" (default on) + "Status" line; *Website data* "Current profile" + "Clear Cookies & Website Data for “X”" ("Clearing…" while running, then "Cleared website data for X."); *Zoom* "Sites with their own zoom: N" + "Reset Zoom on All Sites".

**Proxy** (`:516-589`): toggle "Use a proxy for browsing" (disabled until usable); *Proxy server*: Type picker, Address ("proxy.example.com"), Port ("1080"), Username (optional), Password (optional, secure), "Test" ("Reachable" / "Couldn’t reach it" with a small spinner), "Save" (prominent). Footer text says private tabs and all profiles use it, and pages fail instead of going direct if it stops answering. Caption: Wren's update check and Summaries don't use it; open pages keep connections until reloaded.

**Import** (`:368-398`): sections *Arc*, *Dia*, *ArcX (the old name of this app)*, each with a description and an "Import from …" button; *What can’t be imported from Arc* bullet list (`ArcImporter.notImportable`).

**Passwords** (`:400-512`): toggle "Offer to save passwords and fill them in sign-in forms" (default on) + explanation; "Search passwords" field; list rows (server / account or "(no username)") with "Copy Password" → "Copied" and trash; empty overlay "No saved passwords." / "No matches."; "Never saved for" chips (bordered, small, `xmark.circle.fill`) that re-allow a host; "Refresh" … "Delete All Passwords…" (confirmation "Delete all passwords Wren saved or imported into the Keychain?"); caption "Copied passwords are cleared from the clipboard after 60 seconds." (clipboard cleared only if unchanged since, `:499-511`).

**Screen Time** (`Views/ScreenTimeSettingsView.swift`): toggle "Track browsing time" (`:38`, default on, `Support/ScreenTime.swift:182`). *Today* (`:46-58`): total; "Daily goal" picker No goal/30m/1h/2h/3h/4h/6h (`:48`) with a progress bar that turns orange once reached; "Remind me when I reach it" (`:54`) → one notification per day, title "Daily browsing goal reached", body "You've spent X in Wren today." (`Support/ScreenTime.swift:283-291,315-320`). *Limits* (`:61-109`): "Use limits" (default on, `Support/ScreenTime.swift:487`), "Daily limit" No limit/15m/30m/1h/2h/3h/4h (`:63`), "Left today", per-site rows, domain field + minutes picker (width 110, `:84`) + "Add" (`:89`); paused banner "Limits are paused until <time>." + "Resume" (`:98-100`). Footer (`:107`): calm page replaces site, Continue for 15 minutes, days run midnight to midnight. *Most visited today* (`:111`, top 8, `Support/ScreenTime.swift:77`) rows with bar. *Last 7 days* (`:122`) capsule bars: today accent, others secondary 35 %, height `max(4, 64*s/peak)`, frame 88, peak floor 60 s. "Clear Screen Time Data…" (`:127`) → alert with "Clear Data" (`:144`) and "This removes the recorded browsing time for every day." (`:146`). Footer (`:130`): per site per day, file on this Mac, 90 days, never sent anywhere.

**Focus** (`Views/FocusSettingsView.swift`): status line and buttons "End Focus" (`:31`) or "25 Minutes" / "50 Minutes" / "Until I Stop It" (`:33-35`); footer "Focus only affects Wren. It does not turn on macOS Focus or change other apps." (`:39`). *While Focus is on*: "Replace the sites below with a calm interruption page" (`:44`, default on, `Support/FocusMode.swift:377`) and "Hold back website notifications" (`:45`, default on, `:378`). *Sites to avoid*: "No sites yet." (`:50`), rows with remove, field + "Add" (`:64`), error "That doesn’t look like a website address." in red caption (`:68`). Footer (`:73`): subdomains covered, allow 10 minutes or end Focus on the page.

**Briefing** (`Views/BriefingSettingsView.swift:12-67`): "Enable the Morning Briefing" (`:21`); "Show it the first time Wren opens each day" (`:22`, disabled when off); "Open Now" (`:24`). Footer: turning it off removes it from start page, command bar, menus (`:26`). *Feeds*: "Show the intelligence feed" (`:31`), empty "No feeds. Add RSS or Atom feeds from the feed module in the briefing." (`:33`), each feed + "Remove" (`:35-39`); footer: fetched only on add, when the briefing opens and data is >30 min old, or on refresh; no cookies (`:41`). *Your day*: "Show today's calendar events" / "Show reminders due today" (`:46-49`), macOS asks for access on first enable (`:51`). *Stored on this Mac*: counts for Reading Queue, Notes, Captured items, Saved sessions (`:56-59`).

**Developer** (`Views/BriefingSettingsView.swift:70-107`): "Developer Mode" toggle (`:85-87`) adds the Developer menu and page Developer context menu and makes pages inspectable (`:89`). Shortcuts list: Web Inspector ⌥⌘I, View Page Source ⌥⌘U, JavaScript Console ⌥⌘J, Navigation Diagnostics ⌥⌘L, Viewport Tools ⌥⌘V, Search Open Tabs ⇧⌘A (`:93-98`).

**Summaries** (`Views/SummarySettingsView.swift`): "Summarise with" provider picker (`:25`); route footer: "Summaries run on this Mac. Nothing leaves it." / Ollama on remote host / "Summaries are made by Anthropic…" / "Save an Anthropic API key below to use the cloud." (`:101-113`). *Ollama*: address field (default `OllamaProvider.defaultURL`), Model ("Automatic (first Llama model)") (`:37-38`); orange `exclamationmark.triangle.fill` warning when the address is not loopback (`:39-47`); help "Install Ollama … ollama pull llama3.2" (`:48`). *Anthropic (cloud)*: "Allow summaries in the cloud" (`:53`), Model field (`:55`), API key SecureField + "Save Key" → Keychain, or "An API key is saved in your Keychain." + "Remove Key" (`:57-74`); footer warns page text/title/address are sent, private tabs too (`:81`). "Test Connection"/"Testing…" (`:87`): results "Ollama is running, but no models are installed." / "Connected. Models: …" (first 4) / "Connected to Anthropic. The key works." (`:138-169`).

**Extensions** (`Views/ExtensionsViews.swift:69-189`): unsupported → "Extensions need macOS 15.4 or later…" (`:85`). *Installed* header with small spinner while installing and "Add Extension…" (`:101-108`); empty "No extensions yet." (`:91`); red caption install error (`:110-115`). Row (`:141-189`): icon 24×24 (fallback `puzzlepiece.extension`, secondary), name medium + version caption, summary caption ≤2 lines, errors caption ≤3 lines (orange if loaded, else red), "Remove" link-style caption, small switch on the right; HStack top-aligned spacing 10, VStack spacing 2, vertical padding 2. Remove → confirmation "Remove “Name”?" / "Its files are deleted from Wren." (`:127-137`). *How it works* captions (`:117-123`): WebKit extension engine; unpacked folder, .zip, .crx or app; open from puzzle button; Inspect Element.
- Toolbar puzzle button (`:6-52`): only when ≥1 extension installed (`:11`); borderless menu, no indicator, icon `puzzlepiece.extension` (`.fill` when any badge) at toolbar icon size medium weight, frame iconButton square, textSecondary, tooltip "Extensions" (`:37-47`). Items: name or "name  ·  badge", extension icon or puzzle symbol, disabled if not enabled for tab (`:14-29`); empty "No extensions are turned on" (`:31`); divider; "Add Extension…" (`plus`), "Manage Extensions…" (`gearshape`, opens Settings) (`:34-35`). Popups are NSPopovers anchored to the button (`:55-67`).

## 1.14 Menu bar and keyboard shortcuts

Windows mapping: ⌘ → Ctrl, ⌥ → Alt, ⌃ → Ctrl (where it does not collide; ⌃1–9 for spaces collides with Ctrl+1–9 for tabs, so the port needs a different modifier, e.g. Ctrl+Alt+1–9), ⇧ → Shift.

**App menu** — "Check for Updates…" after About (`App/BrowserCommands.swift:178-186`).

**File** (`App/BrowserCommands.swift:9-41, 43-47`)

| Item | Shortcut | Notes |
|---|---|---|
| New Tab | ⌘T | *toggles* the command bar in new-tab mode |
| Open Location… | ⌘L | command bar for the current tab |
| Command Bar… | ⌘K | same as ⌘L |
| New Private Tab | ⇧⌘N | |
| Reopen Closed Tab | ⇧⌘T | disabled when nothing to reopen |
| Close All Private Tabs | — | disabled without private tabs |
| Import from Arc… / Import from Dia… / Import from ArcX (old Wren)… | — | open the import windows |
| Close Tab | ⌘W | animated `standard` |
| Close Window | ⇧⌘W | |
| Save Page As… | ⇧⌘S | |
| Export as PDF… | — | |
| Page Setup… / Print… | — / ⌘P | |

**Edit → Find** (`:49-56`): Find… ⌘F · Find Next ⌘G · Find Previous ⇧⌘G.

**View** (`:58-89`): Hide/Show Sidebar ⌘S · Reload Page ⌘R · Reload Page From Origin ⇧⌘R · Stop Loading ⌘. · Zoom In ⌘= · Zoom Out ⌘- · Actual Size ⌘0 · Open/Close Split View ⌃⇧= · Picture in Picture ⌥⌘P · Open Peek as Tab ⌘O (enabled only while a Peek is open) · Close Peek Esc (enabled only when `escapeClosesPeek`, so the command bar, find bar and rename keep their own Esc).

**History** (`:91-106`): Back ⌘[ · Forward ⌘] · Show All History ⌘Y · Show Archived Tabs.

**Tabs** (`:108-144`): Next Tab ⇧⌘] and ⌃Tab · Previous Tab ⇧⌘[ and ⌃⇧Tab · Pin / Unpin Tab ⌘D · Back to Pinned URL ⌥⌘R · Set Pinned URL to This Page · Copy Link ⇧⌘C · Rename Tab… · Add to Favorites · Select Tab 1…9 ⌘1…⌘9.

**Spaces** (`:146-159`): Switch Space… ⇧⌘P · Next Space ⌥⌘→ · Previous Space ⌥⌘← · New Space… · one item per space (first 9) with ⌃1…⌃9.

**Tools** (`App/WorkspaceCommands.swift:196-227`): Morning Briefing ⇧⌘B (toggle; disabled if Briefing is off) · Quick Capture… ⌥⌘N · Add Note to This Page… · Save Page to Reading Queue · Summarise This Page ⌥⌘S (toggles the panel) · Copy Citation ⌥⌘C · Copy Citation As ▸ (each style) · Search Open Tabs… ⇧⌘A · Close Duplicate Tabs… · Save Space as Session….

**Developer** (`App/WorkspaceCommands.swift:229-257`; all but the toggle require Developer Mode): Open Web Inspector ⌥⌘I · View Page Source ⌥⌘U · JavaScript Console ⌥⌘J · Navigation Diagnostics ⌥⌘L · Viewport Tools ⌥⌘V · Copy Page URL · Copy Page Title and URL · Clear Data for This Site… · ☑ Developer Mode.

**Window** (after arrangement, `App/BrowserCommands.swift:165-173`): Tab Memory (Debug) ⌥⌘M · Import from Arc… · Import from Dia… · Import from ArcX (old Wren)… · Add Extension….

**Help** (`:161-163`): Welcome Tour (replaces the default Help menu).

Settings… ⌘, is the standard app-menu item (`App/WrenApp.swift:56-59`).

# 2. UI

## 2.1 Design tokens (`Support/DesignSystem.swift`)

All values are points (macOS pt = Windows effective pixel at 100 % scale). "Light / Dark" columns are the two values of each `dynamic(light:dark:)` colour (`DesignSystem.swift:138-142`). `white: x` means an sRGB grey with R=G=B=x (0–1); alpha is given separately. Hex is the nearest 8-bit value (`#RRGGBB` + alpha %).

### Spacing — 4-pt scale (`DesignSystem.swift:8-17`)

| Token | Value |
|---|---|
| `Spacing.xxs` | 4 |
| `Spacing.xs` | 8 |
| `Spacing.sm` | 12 |
| `Spacing.md` | 16 |
| `Spacing.lg` | 20 |
| `Spacing.xl` | 24 |
| `Spacing.xxl` | 32 |
| `Spacing.xxxl` | 40 |

### Corner radii (`DesignSystem.swift:21-26`)

All rounded rectangles use `style: .continuous` (squircle). On Windows, a plain `CornerRadius` of the same value is the closest match.

| Token | Value | Used for |
|---|---|---|
| `Radius.control` | 6 | toolbar-button hover plates, close "x" plate, Tidy/Clear plates |
| `Radius.item` | 8 | sidebar rows (`Sidebar.rowRadius`) |
| `Radius.panel` | 12 | content panel, overlay sidebar, private group |
| `Radius.floating` | 16 | command bar, Peek, cards (`FloatingSurface` default) |

### Icon (SF Symbol) point sizes (`DesignSystem.swift:30-37`)

| Token | Size | Role |
|---|---|---|
| `Icon.toolbar` | 13, weight medium | every 28-pt toolbar button |
| `Icon.inline` | 12 | leading glyphs in rows; buttons inside the address pill |
| `Icon.micro` | 9 | disclosure chevrons, status marks |

### Sidebar metrics (`DesignSystem.swift:41-73`)

| Token | Value | Notes |
|---|---|---|
| `widthKey` | `"sidebarWidth"` (UserDefaults) | |
| `defaultWidth` | 264 | |
| `minWidth` / `maxWidth` | 224 / 420 | |
| `rowHeight` | 36 | every row: pinned, open, folder, New Tab |
| `rowSpacing` | 2 | vertical gap between rows |
| `gap` | 10 | gap between blocks and horizontal inset of their contents |
| `rowPadding` | 10 | horizontal padding inside a row |
| `rowRadius` | 8 | |
| `pillHeight` / `pillRadius` | 34 / 10 | address pill |
| `tileHeight` / `tileRadius` | 44 / 10 | favorite tiles |
| `tileColumns` | 2 | |
| `favoritesMinHeight` / `MaxHeight` | 96 / 134 | grid scroll cap = `min(134, max(96, sidebarHeight × 0.24))` (`:64-66`) |
| `favicon` / `tileFavicon` | 16 / 20 | |
| `iconButton` | 28 | square hit area + hover plate of toolbar buttons |
| `pillButton` | 26 | buttons inside the 34-pt pill (4-pt inset each side) |

### Type (`DesignSystem.swift:75-93`) — system font (SF Pro → use Segoe UI Variable on Windows)

| Token | Size | Weight | Notes |
|---|---|---|---|
| `largeTitle` | 30 | semibold | |
| `title` | 17 | medium | sheet titles |
| `sectionHeader` | 11 | semibold | rendered UPPERCASE with 0.6 tracking (`:222-231`) |
| `row`, `body` | 13 | regular | |
| `rowEmphasized` | 13 | medium | |
| `secondary` | 11.5 | regular | |
| `input` | 19 | regular | command-bar field |
| `shortcut` | 11 | medium, monospaced | `ShortcutHint` (`:211-219`), colour `textTertiary` |
| `tabTitle` / `tabTitleSelected` | 13 | regular / medium | |
| `spaceHeader` | 13 | semibold | |
| `address` | 13 | medium | URL pill host |
| `sidebarSecondary` | 12 | regular | |
| `sidebarAction` | 11.5 | regular | Tidy / Clear |

The sidebar never uses uppercase or tracking (`:86`).

### Neutral palette (`DesignSystem.swift:97-136`)

| Token | Light | Dark | Use |
|---|---|---|---|
| `content` | white 1.0 (#FFFFFF) | white 0.135 (#222222) | page/content surface |
| `floating` | white 0.995 (#FEFEFE) | white 0.17 (#2B2B2B) | command bar, Peek, cards |
| `floatingEdge` | black @ 14 % | white @ 14 % | 0.5-pt edge of floating surfaces |
| `textPrimary` | white 0.12 (#1F1F1F) | white 0.93 (#EDEDED) | |
| `rowText` | white 0.22 (#383838) | white 0.84 (#D6D6D6) | unselected sidebar rows |
| `textSecondary` | white 0.38 (#616161) | white 0.66 (#A8A8A8) | ≈6:1 contrast |
| `textTertiary` | white 0.50 (#808080) | white 0.55 (#8C8C8C) | ≈4:1 |
| `itemSelected` | black @ 7.5 % | white @ 10 % | |
| `itemHover` | black @ 4 % | white @ 5.5 % | |
| `fill` | black @ 5 % | white @ 7 % | |
| `hairline` | black @ 8 % | white @ 8 % | |
| `shadow` | black @ 8 % | black @ 35 % | all drop shadows |
| `sidebarPill` | white @ 42 % | white @ 9 % | address pill fill |
| `sidebarTile` | white @ 34 % | white @ 7 % | favorite tile |
| `sidebarTileHover` | white @ 50 % | white @ 11 % | |
| `sidebarActive` | white @ 72 % | white @ 14 % | selected row / active favorite |
| `sidebarHover` | white @ 28 % | white @ 6 % | hover plate for rows & buttons |
| `selectionRing` | black @ 28 % | white @ 34 % | 1-pt ring on the active favorite |
| `sidebarDivider` | black @ 9 % | white @ 9 % | pinned/open divider |
| `placeholder` | white 0.30 (#4D4D4D) | white 0.74 (#BDBDBD) | pill placeholder |
| `iconDisabled` | white 0.66 (#A8A8A8) | white 0.40 (#666666) | disabled glyphs (no extra opacity) |
| `notification` | sRGB (0.96, 0.27, 0.27) = #F54545 | same | unread dot |
| `privateTint` | sRGB (0.33, 0.31, 0.78) = #5450C7 | (0.66, 0.65, 1.0) = #A8A6FF | private glyph & text |
| `privateWash` | (0.33, 0.31, 0.78) @ 10 % | (0.55, 0.54, 0.98) @ 18 % = #8C8AFA@18 % | private group / badge fill |

Accent colour (`Color.accentColor`) = the user's macOS accent (blue by default) — use the Windows system accent.

### Space tint (`DesignSystem.swift:146-176`, drawn by `SpaceTint`, `Views/BrowserWindowView.swift:318-336`)

* Colour is first muted: convert to HSB, multiply saturation by **0.9**, keep hue and brightness (`DesignSystem.swift:154-164`).
* Drawn as one vertical `LinearGradient` top→bottom with **9 stops** (steps = 8) whose opacity follows smoothstep `e = t²(3−2t)`: `opacity(t) = top + (bottom − top)·e` (`:169-175`).
  * Light: top **0.26** → bottom **0.10** (`:147-148`).
  * Dark: top **0.38** → bottom **0.16** (`:149-150`), plus a second gradient of **black** from 0 → **0.20** with the same easing (`:156`, `BrowserWindowView.swift:329-332`).
* It sits over the window's vibrancy material (`NSVisualEffectView` `.sidebar`, `.behindWindow` — `BrowserWindowView.swift:276`). Windows equivalent: Mica (or Acrylic) backdrop + the gradient brush on top.

Stops for copy-paste (t, eased e): 0→0, .125→.0430, .25→.1563, .375→.3164, .5→.5, .625→.6836, .75→.8438, .875→.9570, 1→1.

### Borders (`DesignSystem.swift:202-207`)

`Border.hairline` = 0.5 (surface edges), `Border.ring` = 1 (selection/focus rings).

### Motion (`DesignSystem.swift:180-199`) — none overshoot; all become instant (`nil`) when the OS "Reduce motion" setting is on (`:181-185`).

| Token | Curve | Duration | Used for |
|---|---|---|---|
| `hover` | ease-out | 0.12 s | pointer hover feedback |
| `quick` | ease-out | 0.16 s | selection, favorite activated |
| `standard` | ease-in-out | 0.22 s | rows added/removed, Tidy, Clear, sidebar show/hide |
| `space` | ease-in-out | 0.30 s | space switch slide |
| `surface` | ease-out | 0.18 s | command bar / Peek in & out |
| `tint` | ease-in-out | 0.30 s | background tint cross-fade |

SwiftUI `easeOut` = cubic-bezier(0, 0, 0.58, 1); `easeInOut` = cubic-bezier(0.42, 0, 0.58, 1) — use these as WinUI `KeySpline`s.

### Shared components

* **`ShortcutHint`** — 11 pt medium monospaced, `textTertiary` (`DesignSystem.swift:211-219`).
* **`SectionHeader`** — 11 pt semibold, uppercased, tracking 0.6, `textTertiary`; only in the command bar and start page (`:222-231`).
* **`EmptyStateView`** — VStack spacing 8: SF Symbol 22 pt `textTertiary` with 4 bottom padding; title 13 medium `textPrimary`; optional message 11.5 `textSecondary`, centred, wraps; max width 280, padding 20, centred in available space (`:235-262`).
* **`SidebarTextButton`** (Tidy, Clear, Close All) — HStack spacing 4; optional symbol 12 pt medium; label 11.5 pt; foreground `textSecondary` → `textPrimary` on hover; horizontal padding 8 (0 when icon-only, min width 26); height 24; hover plate `sidebarHover`, radius 6; hover animation 0.12 s (`:267-307`).
* **`FloatingSurface`** — opaque `floating` fill, clipped to radius 16 (default), 0.5-pt `floatingEdge` inner stroke, **one** shadow `shadow` colour, blur radius 24, y-offset 8 (= radius/3) (`:311-331`). No material/acrylic.
* **`horizontalEdgeFade(10)`** — masks the leading and trailing 10 pt of a horizontal strip with a clear→opaque gradient (`:336-346`).

## 2.2 Main window (`App/WrenApp.swift`, `Views/BrowserWindowView.swift`)

* One main `Window("Wren", id: "main")`, hidden title bar, default size **1280 × 820**, minimum **760 × 480** (`App/WrenApp.swift:10-20`). Closing the last window does not quit (`:74-76`).
* Auxiliary windows: History & Bookmarks 680 × 560, Tab Memory 760 × 480, Import from Arc 600 × 720, Import from Dia 600 × 720, Import from ArcX 600 × 620, and the standard Settings window (`App/WrenApp.swift:27-60`).
* Layout (`BrowserWindowView.swift:21-48`): `HStack(spacing 0)` = **sidebar** | **content**.
  * Sidebar width = `min(preferred, max(224, windowWidth × 0.4))` — never more than 40 % of the window (`:26`). Preferred width persisted in UserDefaults `sidebarWidth`, default 264.
  * Below a window width of 720 the layout is "compact" and the sidebar never docks (`:24, :27`).
  * Content panel (`MainContentView`) is inset **8** top, **8** bottom, **8** right, and **0** left when the sidebar is docked (8 when it isn't) (`:44-47`). So the page panel floats on the tinted window background.
  * The whole window background is `SpaceBackground` = vibrancy material `.sidebar`/`.behindWindow` + the space tint (`:272-278`, `:283-306`). The sidebar has no background of its own — it *is* the window background.
* **Traffic lights** (close/min/zoom) are hidden whenever the sidebar is neither docked nor peeking (`:123-125`, `:339-367`). The toolbar reserves **72 pt** for them, 0 in full screen (`SidebarView.swift:170-185`).
* **Resize handle**: invisible 8-pt-wide strip on the sidebar's right edge, offset +4 pt outward (`BrowserWindowView.swift:35-39, 240-268`), column-resize cursor, drag min distance 1, clamps 224…420; double-click resets to 264; tooltip "Drag to resize the sidebar · double-click to reset".
* **Auto-hidden sidebar (overlay)** (`:50-91`):
  * An 8-pt-tall drag strip along the top replaces the title bar (`:52-54`).
  * A **6-pt** invisible hot zone on the left edge; hovering it shows the overlay (`:57-63`).
  * Overlay = `SidebarView` at the same width, background `SpaceBackground(material: .menu, .withinWindow)`, clipped radius **12**, 0.5-pt `floatingEdge` stroke, shadow `shadow` colour radius **20**, x-offset **4**, inset 8 top/bottom/left (`:66-82`). Enters/leaves with move-from-leading + opacity, `standard` 0.22 s (`:90`, `:133`).
* Command bar overlay: transition opacity + offset y −6, `surface` 0.18 s ease-out (`:106-112`, `:134`).
* Window sheets (one at a time, queued): tab-icon picker, page note, session name, tab rename, Space editor (`:135-152`, `:195-224`).

## 2.3 Sidebar (`Views/SidebarView.swift`)

Vertical stack, spacing 0 (`:17-27`):

1. **Toolbar row** — height **40**, horizontal padding **6** (= gap 10 − 4), HStack spacing 2; is a window-drag area (`:146-165`). Contents left→right: 72-pt traffic-light spacer; sidebar toggle `sidebar.left` (docked: "Hide Sidebar ⌘S"; overlay: "Keep Sidebar Open ⌘S"); spacer; Back `arrow.left` (⌘[), Forward `arrow.right` (⌘]), Reload `arrow.clockwise` / Stop `xmark` while loading (⌘R / ⌘.); Extensions button (`:197-233`).
   * `ToolbarIconButton`: glyph 13 pt medium in a 28 × 28 frame; hover plate `sidebarHover` radius 6, only when enabled; foreground `textSecondary`, disabled `iconDisabled`; hover anim 0.12 s (`:235-261`).
2. **Address pill** (`AddressField`, `:267-324`) — inset 10 left/right, 10 below. Height **34**, radius **10**, fill `sidebarPill`; leading padding 12 (rowPadding + 2), trailing 4; HStack spacing 2.
   * Label: host without `www.`, 13 pt medium, `textPrimary`, single line, middle-truncated (`:326-347`). Empty tab: `magnifyingglass` 12 pt + "Search or enter website" 12 pt, colour `placeholder` (`:280-287`).
   * Right side, in order: **Private badge** (eyeglasses 10 pt semibold + "Private" 11.5 medium, `privateTint` on capsule `privateWash`, height 20, h-padding 6, `:350-367`); **Zoom badge** "125%" 11.5 pt monospaced digits `textTertiary`, h-padding 4, shown when zoom ≠ 100 % (`:370-390`); **Copy link** `link` (26 × 26, `:392-415`) when the tab has a URL; **Site controls** `slider.horizontal.3` 26 × 26 menu (`:418-546`).
   * Load progress fills the pill from inside, clipped to its shape (`:316-322`, see `LoadProgressFill`).
3. **Status pills** (`StatusPills`) — see §2.x.
4. **Space swipe area** — one page per space = Favorites grid + tab list (`:55-134`).
5. **Space bar** (`SpaceBar`) at the bottom.

### Favorites grid (`:554-693`)

* Inset 10 horizontally, 10 below. 2 columns; HStack/VStack spacing **8**; tile height **44**, radius **10**. An odd last favorite spans the full row (`:594-607`).
* Grid height = rows × 44 + (rows−1) × 8; if larger than the cap (`favoritesLimit`) it scrolls without indicators at the cap height (`:589-629`).
* Tile (`:707-789`): icon 20 pt (favicon, or custom emoji/glyph; falls back to the title's letter); fill `sidebarTile`, hover `sidebarTileHover`, active (selected tab shows this favorite's URL) `sidebarActive` + 1-pt `selectionRing` stroke. Unread dot: 7 × 7 circle `notification` at top-right of the icon, offset (+4, −4) (`:725-730`, `:792-810`).
* Drop targets: grid-wide background `accentColor @ 12 %` with radius 12, outset 4; while any non-private tab is being dragged a dashed outline (1 pt, dash [4,3]) `textTertiary @ 50 %` → `accent @ 60 %` when targeted (`:634-649`). Inserting before a tile shows a 2-pt accent capsule on the tile's leading edge, inset 6 vertically, offset −5 (`:744-754`).
* Empty + dragging: "Drop here to add to Favorites" zone — `star` 12 pt + text 12 pt, height 44, radius 10, dashed [4,3] (`:661-693`).

### Tab list (`:814-994`)

* Vertical scroll, no indicators; VStack spacing **2**, inset 10 horizontally (`:864-878`).
* Order: **Space header** → **Pinned section** → **Today (open tabs) section** → **Private section** (only if private tabs exist).
* **Space header** (`:1023-1094`): height **30** (rowHeight − 6), h-padding 10. Left: `chevron.down` 9 pt semibold `textTertiary` + space name 13 semibold `textPrimary`, spacing 5, tail-truncated — a menu listing all spaces (checkmark on current). Right: `ellipsis` 12 pt in 24 × 24 — the space options menu.
* **Pinned section** (`:888-932`): unfiled pinned tabs, then each folder (folder row + its tabs indented **12**), then a `SectionDivider`. Empty: `DropHint` "Drag tabs here to keep them" — 12 pt text, height 36; dashed outline (1 pt, dash [3,3], radius 8) only while dragging (`:1184-1204`).
* **SectionDivider** (`:1098-1110`): 1-pt line `sidebarDivider` (2 pt `accent @ 70 %` when the pinned zone is a drop target), inset 10 horizontally, in a 20-pt-tall slot.
* **Today section** (`:936-960`): `TidyClearRow` (only if open tabs exist), `NewTabRow`, open tabs, then a 44-pt empty drop area.
* **TidyClearRow** (`:1113-1180`): height 24, right-aligned; three fallbacks by width (`ViewThatFits`): labelled "Tidy" (`wand.and.stars`) + "Clear" (`xmark.circle`) → icon-only → one `ellipsis` menu (26 × 24) with "Tidy Tabs" / "Clear Open Tabs". Feedback text under it (12 pt `textTertiary`).
* **FolderRow** (`:1206-1244`): height 36, h-padding 10, spacing 10; `folder` (closed) / `folder.fill` (open) 12 pt `textSecondary` in 16-pt column; name 13 regular `rowText`; trailing `chevron.right` 9 pt semibold `textTertiary`, rotated 90° when open.
* **NewTabRow** (`:1246-1271`): `plus` 12 pt medium + "New Tab" 13 pt, `textSecondary`, height 36.
* **TabRow** (`:1273-1401`): height **36**, h-padding **10**, spacing **10**; favicon 16; title (`StableWeightTitle`: reserves medium-weight width so selection never shifts text, `:1624-1641`); selected → `textPrimary` + medium weight, else `rowText` regular. Fill: selected `sidebarActive` with a shadow (`shadow` colour, radius 1.5, y 0.5); hover `sidebarHover`; radius 8. Trailing: split-partner mark `rectangle.split.2x1` 10 pt; on hover a close button `xmark` 9 pt semibold in a 20 × 20 plate `sidebarHover` radius 6; otherwise for background tabs a `LoadArc` spinner while loading. Drop insertion: 2-pt accent capsule along the top, inset 6, offset −1.
  * Pinned tab that left its pinned URL: icon becomes `PinnedResetButton` (18 × 18; on hover `arrow.uturn.backward` 10 pt bold in a circle `itemHover`) followed by a "/" in `textTertiary` (`:1302-1313`, `:1472-1507`).
* **Private section** (`:965-1020`): padding 4 around, fill `privateWash` radius 12, 16 below. Header height 30: `eyeglasses` 12 pt `privateTint`, "Private" 13 semibold, and "Close All" text button.

### Space bar (`Views/SpaceSwitcher.swift:145-293`)

* HStack spacing 4; padding 6 horizontal (gap − 4), 8 vertical (gap − 2) (`:151-162`).
* Left→right: **Library button** `archivebox` (28 × 28 toolbar button, "Archive and Downloads"); **Proxy button** `network` / `network.slash` (only once a proxy is configured; 6 × 6 green dot at top-right, offset (−4, 4) while on) (`:125-140`); **space strip**; **"+"** `plus` "New Space".
* Space strip: centred while it fits; otherwise horizontal scroll, no indicators, with 10-pt edge fades, auto-scrolling the current space to centre with `space` 0.30 s (`:184-200`). Row spacing 4, vertical padding 2.
* **SpaceButton** (`:232-273`): 28 × 28; glyph = SF Symbol 13 pt medium or emoji at 12 pt (`SpaceIconView`, `:278-293`); colour `textPrimary` when selected else `textSecondary`. Selected background: `sidebarActive` radius 6 that **slides** between buttons (matched geometry, animated with `space` 0.30 s). Hover: `sidebarHover`. Drop target: fill `spaceColor @ 22 %` and scale 1.12 (`standard` 0.22 s). Tooltip: "Name ⌃N\nProfileName profile" for the first 9 spaces.
* **Library button animations** (`:40-122`): download progress ring = accent circle stroke 2 pt round cap, trimmed 0…max(0.05, fraction), starting at 12 o'clock, inset 2, animated linear 0.25 s; on download start an `arrow.down.doc.fill` 12 pt semibold accent icon drops in from y −26 (ease-in 0.4 s), then shrinks out (scale 0.3, ease-out 0.15 s) and the button bounces to scale 0.86 (spring response 0.2, damping 0.5) and back (spring 0.3/0.55) after 120 ms; on finish a green `checkmark.circle.fill` 14 pt pops (spring 0.3/0.6) for 1.1 s then fades (ease-out 0.2 s). All skipped with Reduce Motion.

### Library popover (`Views/SpaceSwitcher.swift:466-651`)

* Width **340**, padding 16, VStack spacing 12; arrow edge top (from sidebar) or bottom (from toolbar).
* Segmented control "Downloads | Archive"; content area fixed height **260**; footer small borderless buttons.
* Downloads footer: "Clear Finished" (disabled while all are active) … "History…". Archive footer: "N closed tabs" caption … "Show All Archived…".
* Opens on Archive automatically when there are no downloads but there are archived tabs, or on whatever section was requested (`:514-521`).
* **Download row** (`:604-651`): `doc` 18 pt secondary; filename (middle-truncated); status line: "Preparing…", linear progress bar, "Finished", red error (2 lines), "Cancelled"; trailing `xmark.circle.fill` Cancel while active or `magnifyingglass.circle.fill` "Show in Finder" when finished. Rows spaced 8.
* **Archive row** (`:560-602`): height 40, h-padding 8, spacing 12; icon 16; title 13 `textPrimary`; subtitle 11.5 `textSecondary` "Reason · SpaceName · 2 hours ago" (relative, named); "Restore" in accent 11.5 appears on hover; hover fill `itemHover` radius 8. Shows the 40 most recent (`:472-474`).
* Empty states: `arrow.down.circle` "No downloads yet" / "Files you download appear here."; `archivebox` "No closed tabs" / "Tabs you close, tidy, clear or leave unused for a while are kept here so you can reopen them. Favorites are not tabs and never appear." (`:527-528`, `:543-544`).

### Space editor sheet (`Views/SpaceSwitcher.swift:295-462`)

* Width **400**, padding 24, VStack spacing 16. Title "New Space" / "Space Settings" (title2 semibold).
* Fields: Name (rounded text field); "Color" row of palette swatches (spacing 8); "Icon" 8-column grid of 30-pt cells (spacing 4) with `Space.icons` + briefcase.fill, house.fill, star.fill, heart.fill, book.fill, gamecontroller.fill, music.note, cart.fill, sun.max.fill, hammer.fill, airplane, camera.fill (`:309-312`); "or an emoji:" field 60 wide (first character only is kept, `:446`); Profile picker (all profiles, divider, "Create New Profile…") + "New profile name" field when creating one; caption hint (3 variants, `:415-423`).
* Buttons: "Delete Space…" (destructive, edit mode only, disabled with one space) → alert; "Cancel" (Esc); "Create"/"Save" (Return, disabled until name and profile are valid) (`:387-408`, `:321-324`).
* New-space defaults: colour = `palette[spaceCount % paletteCount]`, icon = `nextSpaceIcon()`, profile = current (`:425-431`).

## 2.4 Content panel (`Views/MainContentView.swift`)

* The panel: fill `content`, clipped to radius **12**, shadow `shadow` colour radius **3**, y **1** (`:101-103`). Inset 8 from window edges (see §2.2).
* Stack (top→bottom): optional **Find bar** + 0.5-pt `hairline`; page area (single `TabPane`, `SplitContentView`, or `StartPageView` when no tab / no space); optional **Developer panel** at the bottom (developer mode only) (`:37-71`).
* Overlays on the panel: **Summary panel** top-right, width `min(340, contentWidth − 48)`, `floatingSurface()`, inset 16 top/right, slides in from trailing + fade (`:50-61`); **Briefing** full overlay, fade (`:72-78`); **Notice toast** bottom-centre, 24 above the bottom, fade + offset y 6, `quick` (`:79-86`); **Zoom HUD** top-right, padding 12, fade + scale 0.95 from top-right, `quick` (`:87-94`); **Peek** full overlay (`:95-100`).
* **ContentLayout** constants (`:9-29`): split pane min width 160; page min width 200; summary width 300 (min 200); if the summary can't fit beside the page it floats.
* **Split view** (`:128-142`): native horizontal split (`HSplitView`, 1-pt divider, user-draggable), each pane min width 160. Each pane has a **32-pt header**: h-padding 8, spacing 8, favicon 16, title (13 medium + `textPrimary` if focused, else regular `textSecondary`), "x" 9 pt semibold in 20 × 20 ("Close split view"); header background `itemSelected` (focused) or `fill`; a divider under it. Clicking a header focuses that pane (`:153-184`).
* **TabPane** layers (`:186-217`): web view (or `ViewportHost` in developer viewport mode) → `PrivateStartPage` for an empty private tab → the tab's **snapshot image** (top-aligned, aspect-fill) while waking/sleeping, fade 0.2 s ease-out → `LoadingBar` only when the sidebar is hidden. Overlays: `PasswordPromptCard` top-right, `InterruptionOverlay` full.
* **Zoom HUD** (`:227-254`): capsule, height 32, h-padding 12, spacing 8, 12 pt medium; "125%" (monospaced digits, min width 40) · `minus` · `plus` (20 × 20 each) · "Reset" (disabled at 100 %). Background `.regularMaterial` (Acrylic on Windows), 0.5-pt `hairline` stroke, shadow radius 8, y 2.
* **Find bar** (`:256-301`): height 36, h-padding 12, spacing 8, background `.bar` material. `magnifyingglass` 12 pt `textSecondary`; plain field "Find on page"; red "Not found" 11.5 pt when no match; `chevron.up` (⇧⌘G) and `chevron.down` (⌘G) 12 pt in 22 × 22; "Done". Slides from top + fade, `quick`.

## 2.5 Peek (`Views/PeekView.swift`)

* Full-panel scrim black @ **16 %**; click it to close (`:12-15`).
* Card: header (40 high, h-padding 8, spacing 8): close `xmark` ("Close Peek Esc"), back `chevron.left`, spacer, favicon 14, centred title 13 medium `textPrimary` over host 11.5 `textSecondary`, spacer, `link` "Copy Link", `arrow.up.left.and.arrow.down.right` "Open as Tab ⌘O" (`:34-66`). 0.5-pt `hairline` under the header; then the web view with its own `LoadingBar` (`:16-26`).
* Surface: `floatingSurface(fill: content, shadowRadius: 28)` → radius 16, `floatingEdge` stroke, shadow radius 28 y 9.33. Inset **40** left/right and **24** top/bottom inside the content panel (`:27-29`). Fades in/out, `surface` 0.18 s (`MainContentView.swift:105`).

## 2.6 Load indicators (`Views/LoadingViews.swift`)

* **LoadingBar** — 2-pt line at the top of the page in the **space colour** (accent if none), width = progress × page width; progress and visibility animate with `standard` 0.22 s (`:9-27`). Only when the sidebar is hidden, and always inside Peek.
* **LoadProgressFill** — inside the address pill: space colour @ **18 %** growing left→right, same animation (`:30-49`).
* **LoadArc** — background-tab spinner: 12 × 12 circle trimmed 0.08…0.72, stroke 1.5 pt round cap `textSecondary`, in an 18 × 18 frame, rotating 360° linear 0.9 s forever (none with Reduce Motion) (`:53-69`).

## 2.7 Command bar (`Views/CommandBarView.swift`)

* Scrim: black @ **8 %** over the whole window; click closes (`:36-39`).
* Card: max width **640** (shrinks with the window), `floatingSurface()` (radius 16, 0.5-pt edge, shadow 24/y 8), inset 24 horizontally, **96** from the top (`:127-130`).
* Input row: height **56**, h-padding 20, spacing 12. Leading glyph 16 pt regular `textTertiary`: `magnifyingglass` (all), `rectangle.stack` (tab search), `square.stack` (space switcher). Field 19 pt `textPrimary`. Clear button `xmark.circle.fill` 14 pt `textTertiary` when text is non-empty (`:42-74`).
* Placeholders: "Go to website, search or run a command" (⌘L), "Search Google, enter website, or + to capture" (new tab; engine name varies), "Search open tabs in every Space…", "Switch to space…" (`:140-146`).
* Results: 0.5-pt hairline, then scroll list max height **400**, padding 8 horizontal & bottom. Each group: `SectionHeader` (11 pt uppercase, tracking 0.6) with padding 12 horizontal, 12 top, 4 bottom (`:76-108`).
* **CommandRow** (`:592-653`): height **32**, h-padding 12, spacing 12; icon 18 × 18 frame (space glyph in its colour / favicon 16 / SF Symbol 13 pt medium `textSecondary`, default `circle`); title 13 `textPrimary`, tail-truncated, layout priority 1; subtitle 11.5 `textSecondary` beside it (gives way first); trailing shortcut hint, or on the highlighted row the trailing verb ("Switch to Tab", "Open Page", "Open", "Show in Briefing") 11.5 `textTertiary`; `return` glyph 10 pt semibold, visible only when highlighted. Highlight fill `itemSelected`, radius 8.
* Empty results in tab/space scope: hairline + "No matching tabs" / "No matching spaces" 13 pt `textSecondary` centred in 56 pt (`:115-124`).
* Section titles (`:548-561`): Go to · Search the Web · Open Tabs · Favorites · Spaces · Bookmarks · History · Actions · Quick Capture · Notes · Reading Queue · Captured.

## 2.8 Start page (`Views/StartPageView.swift`)

Shown when the current space has no selected tab (`Views/MainContentView.swift:120-122`). Vertically scrolls only if the window is too short (`:11-18`). Page padding 24 horizontally. Top to bottom:

1. Spacer ≥ 40.
2. Greeting 30 semibold `textPrimary` — "Good morning" 05–11, "Good afternoon" 12–16, "Good evening" 17–21, "Good night" otherwise (`:116-123`); subtitle "What are you looking for?" 15 pt `textSecondary`; spacing 8; 24 below.
3. Search field: max width **520**, height **46**, h-padding 16, padding 32 outside; `magnifyingglass` 14 pt `textTertiary` + field 15 pt "Search {engine} or enter website"; fill `fill`, radius 12; border 0.5 `hairline` → 1 pt accent @ 45 % when focused (0.16 s) (`:41-63`). Focused on appear.
4. Space chips (only with > 1 space), max width 520, 20 above; scrolls with 16-pt edge fades if they don't fit. Chip: height 28, h-padding 12, spacing 6; space icon 12 pt in the space colour; name 12 pt (medium + `textPrimary` if current, else regular `textSecondary`); capsule fill space colour @ 14 % if current, `itemHover` on hover (`:173-200`).
5. "Morning Briefing" capsule button (if enabled): `scope` icon + label 12 medium `textSecondary`, height 28, h-padding 12, fill `fill`, 16 above; tooltip "Your day at a glance ⇧⌘B" (`:81-97`).
6. Spacer ≥ 32.
7. **Destinations**: up to 6 pinned tabs of the space as tiles, spacing 20 — 52 × 52 plate radius 12 (`fill`, `itemSelected` on hover) with a 22-pt icon, title 11 pt `textSecondary` width 72 single line (`:202-228`). Then **Recent** (max width 420): `SectionHeader` "RECENT" + up to 4 history entries, one per host, newest first (`:161-170`); row height 30, h-padding 8, favicon 14, title 13 `rowText`, host 11.5 `textTertiary` right; hover `itemHover` radius 8 (`:230-261`). 40 below.

Return in the field opens the query (URL or search) in a new tab and clears the field (`:125-130`).

## 2.9 Private start page (`Views/PrivateStartPage.swift`)

Shown over an empty private tab (`Views/MainContentView.swift:193-195`). Left-aligned column, max width 520, padding 32, spacing 20, background `content` (`:22-90`):
* Header: `eyeglasses` 22 pt medium `privateTint` in a 44 × 44 circle `privateWash`; "You're browsing privately" 30 semibold.
* Search field as on the start page, focus ring `privateTint @ 50 %`; Return loads in **this** tab.
* "Not saved on this Mac" (13 medium) + three ✓ rows (checkmark 9 pt bold `privateTint`, text 13 `textSecondary`): "History, and the Archive or reopen list for these tabs" · "Cookies, sign-ins and website data, erased when the last private tab closes or Wren quits" · "Screen Time per-site time, saved passwords and favicons" (`:9-13`).
* "Not hidden" + "The sites you visit, your network provider, and your employer or school can still see your activity. Files you download and bookmarks you add are kept." (`:15`).

## 2.10 Sheets: notes, session name, notice toast (`Views/WorkspaceSheets.swift`)

* **NoteSheet** width **460**, padding 20, spacing 12: "Notes" (17 medium), page title and URL (11.5, secondary/tertiary); list of existing notes for that page (max height 150) each with text (selectable), "Edited 3m ago", and borderless Edit / Copy / Delete buttons, divided; a `TextEditor` min height 90 with a hairline border radius 6; footer "New note"/"Editing note" · Open Page · Cancel (Esc) · Save (Return; disabled when empty and not editing) (`:4-68`).
* **SessionNameSheet** width **380**, padding 20: "Save Session"; explanation "Saves the tabs of {Space} so you can reopen them together. Your open tabs are not changed."; "Session name" field; Cancel / Save (`:71-101`).
* **NoticeToast** — capsule, height 30, h-padding 14, text 12 medium white, fill black @ 78 %, 0.5-pt white @ 12 % border, shadow black @ 25 % radius 8 y 2 (`:104-120`). Same in light and dark.

## 2.11 Status pills and interruption screen (`Views/InterruptionView.swift`)

* **Status pills** under the address pill (`:113-181`), refreshed every 30 s: height **26**, h-padding 10, spacing 8, `sidebarPill` fill radius 10, inset 10 left/right and 10 below; glyph 12 pt medium + text 12 pt, colour `textSecondary`.
  * Focus: `scope` "Focus · 18 min left" (or "Focus is on") + accent "End" button (12 medium).
  * Limit approaching: `hourglass` "Daily limit · 9 min left" or "example.com · 9 min left" (no button).
* **Interruption screen** (`:30-109`) replaces the page (fade) when Focus or a limit blocks the site: centred column spacing 16, padding 24, background `content`; glyph 34 pt light `textSecondary` (`scope` for Focus, `hourglass` for limits); title (title2 semibold ≈ 22 pt): "Focus is on" / "You’ve reached today’s limit" / "You’ve reached your limit for {domain}"; detail callout (≈ 16 pt) max width 380, centred; buttons (spacing 12, 8 above):
  * Focus: **Close Tab** (prominent/accent), "Allow for 10 Minutes", "End Focus". Detail: "{host} is on your Focus list." + "Focus ends in 18 min." (updates every 30 s) or "Focus stays on until you end it."
  * Limit: **Close Tab**, "Continue for 15 Minutes", "Change Limits…" (opens Settings). Detail: "You set a daily limit of 2 h. It starts over at midnight. You can continue for a bit, or change the limit in Settings." / "You set a limit of 30 min a day for {domain}. It starts over at midnight."

## 2.12 Icons (`Support/Favicons.swift`)

* **FaviconView** (`:52-108`): image clipped to radius size/4; while loading shows nothing (clear); on failure a **letter tile**: rounded square radius size/4, fill `sidebarActive`, the first letter of the host without "www." (or of the favorite's title when `prefersFallbackText`), uppercased, `size × 0.62` semibold `textSecondary`; with no letter, `globe` at `size × 0.6` (`:110-130`). Never a generic globe when a letter is available.
* **TabIconView** (`:134-174`): custom icon (emoji or symbol) or favicon; changes animate scale 0.6 + fade with `quick` 0.16 s. Private tabs never fetch a favicon — always a letter tile from the host/title (`:162-174`).
* **CustomTabIcon** (`:177-201`): SF Symbol resized to fit, medium weight, padding 6 % of size, tinted with the chosen colour (default `textSecondary`); emoji at `size × 0.92`.

## 2.13 Tab icon picker (`Views/TabIconPicker.swift`)

Popover on the tab row (arrow on the trailing edge) in the docked sidebar; a window sheet otherwise (`:4-15`, `Views/SidebarView.swift:1393-1396`). Width **312**, padding 16, spacing 12 (`:141-154`). Changes apply immediately.
* Header: current icon 22 pt in a 32 × 32 plate (`fill`, radius 8); tab title 13 medium; emoji field 30 × 26 (`fill`, radius 6, 15 pt, centred) keeping only the first grapheme; small bordered "Emoji" button (`face.smiling`) that opens the system emoji palette (Windows: Win+.) (`:158-197`, `:288-297`).
* Search field: height 28, h-padding 8, `fill` radius 6, `magnifyingglass` 11 pt, "Search symbols", clear button (`:199-223`). Typing an exact SF Symbol name not in the catalogue adds it first.
* Symbol grid: 8 columns × 30-pt cells, spacing 4, visible height 5 rows (166 pt), scrolls. 70 curated symbols in groups Work, School, Social, Media, Dev, Shopping, Travel, Everyday with search keywords (`:25-99`). Empty: "No matching symbols".
* **SymbolCell** (`:300-329`): 30 × 30, glyph 13 medium in the tint; selected fill `itemSelected` + 1-pt accent @ 60 % ring; hover `itemHover`; radius 6.
* Tint swatches: "Default" (`textSecondary`) + the 8 space palette colours; **SwatchButton** 18-pt circle with 2-pt padding, selected ring 1.5 pt `textPrimary` (`:331-350`). Dimmed to 50 % when the current icon is an emoji.
* Footer (small controls): "Reset to Website Icon" (disabled without a custom icon) … "Done" (Return).

The **Space editor** reuses `SymbolCell` and `SwatchButton` (`Views/SpaceSwitcher.swift:337-357`).

# 3. UX

## 3.1 Window and sidebar

* **Show/hide sidebar** — ⌘S or the `sidebar.left` button toggles `state.sidebarVisible`; the docked sidebar animates move-from-leading + opacity over 0.22 s ease-in-out (`Views/BrowserWindowView.swift:40, 122`). Toggling it closes any peeking overlay (`:153-155`).
* **Auto-hide peek** — with the sidebar hidden, hovering the 6-pt left hot zone opens the overlay (`:57-63`). It closes when the pointer leaves it, **unless** (a) the resize handle is being dragged, (b) an `NSMenu` is tracking (a context/drop-down menu opened from it), (c) the Library popover is visible, or (d) something has called `holdsSidebarOpen` (e.g. Site Permissions popover) (`:83-89`, `:226`). When a menu/popover/hold ends, it waits **200 ms** and closes only if the pointer is not back over it (`:228-235`). Ending a resize drag also closes it if the pointer is outside (`:160-162`).
* **Resize** — drag the 8-pt edge strip; width = start + Δx clamped 224…420; double-click resets to 264 (`:240-268`).
* **Window drag** — the 40-pt toolbar row (`SidebarView.swift:164`) and, with the sidebar hidden, the 8-pt top margin (`BrowserWindowView.swift:52-54`) drag the window.
* **Full screen** — the traffic-light spacer collapses from 72 to 0 with a 0.22 s animation (`SidebarView.swift:170-185`).
* **Sheets** — only one window sheet shows at a time; others queue and appear when it closes (`BrowserWindowView.swift:135-152, 188-192`). Icon picker and rename are inline popovers/fields in the docked sidebar, and become window sheets when no sidebar is docked (`:135-137`, `SidebarView.swift:1283-1291`).

## 3.2 Sidebar rows

* **Hover** — every row/button fades its hover plate in/out over 0.12 s ease-out. Tab rows show a close "x" only while hovered (opacity transition), replacing the loading spinner (`SidebarView.swift:1326-1346`).
* **Click a tab** — selects it with the `quick` 0.16 s animation (fill, weight change) (`:1367-1370`).
* **Double-click a tab** — inline rename (docked sidebar only); the click still selects first because the double-tap is a simultaneous gesture (`:1371-1374`). Rename field: Return saves, Escape cancels, losing focus saves, the row disappearing saves; an empty name restores the page title (`:1403-1438`). Window sheet version has "Use Page Title", "Cancel" (Esc), "Rename" (Return), field width 320 (`:1441-1468`).
* **Close** — hover "x" or ⌘W; rows fade out (`.opacity` transition) and neighbours slide to close the gap with `standard` 0.22 s (`:984-993`, `:875-877`). Tooltip says "Close Pinned Tab" for pinned tabs.
* **Pinned reset** — a pinned tab whose page differs from its pinned URL shows its icon + "/"; hovering the icon swaps it to a back-arrow; click resets to the pinned URL (`:1472-1507`).
* **Folders** — click toggles open/closed with `standard` animation and chevron rotation 0°→90°; closed folders are remembered **per Space** in UserDefaults key `collapsedFolders.<spaceUUID>` (sorted string array) (`:818-841`, `:897-917`). Opening the icon picker or rename for a tab inside a closed folder opens that folder and scrolls to the row (`:855-862`).
* **Scroll** — on appear the tab list scrolls to the selected tab (`:848-851`).
* **New Tab row** — opens the command bar in "new tab" mode (`:1268`).
* **Space header** — clicking the name opens a menu of spaces (checkmark on the current) ; "⋯" opens: "“Name” Settings…", "New Space…", a disabled "Profile: X" line, an "Archive Open Tabs After" picker (12 Hours / 24 Hours / 7 Days / 30 Days / Never), and "Clear Open Tabs" (disabled when there are none) (`:1029-1090`).
* **Tidy / Clear** — Tidy archives duplicate tabs and groups the rest by site, then shows a feedback line that fades in (`quick`) under the buttons; Clear closes all open (unpinned) tabs (`:1118-1140`). Tooltip for Clear explains the archive period, e.g. "Close all open tabs. Unused open tabs are archived after 12 hours (Library › Archive); pin a tab to keep it." (`:1175-1179`).

## 3.3 Context menus (sidebar)

**Tab row** (`SidebarView.swift:1510-1586`), in order:
1. Pin Tab (`pin`) / Unpin Tab (`pin.slash`)
2. *(pinned only)* Back to Pinned URL (`arrow.uturn.backward`), Set Pinned URL to This Page (`pin.circle`) — both disabled unless the tab has left its pinned URL
3. Add to Favorites (`star`)
4. Rename Tab… (`pencil`); Use Page Title (`arrow.counterclockwise`) when a custom title is set
5. Change Icon… (`face.smiling`)
6. Open in Split View (`rectangle.split.2x1`) — only for a non-selected tab in the current space
7. Move to Space ▸ (`arrow.right.square`) — every other space
8. — Copy Link (`link`), Share… (`square.and.arrow.up`), Duplicate (`plus.square.on.square`), Put to Sleep (`moon.zzz`) when awake and not visible
9. — Unload Tab (`minus.circle`) for awake pinned tabs; Archive Tab (`archivebox`); Close Tab (`xmark`, destructive)

**Private tab row** (`:1589-1615`): Rename Tab…, Copy Link, Duplicate (both disabled without a URL), —, Close Tab, Close All Private Tabs (`eyeglasses`).

**Favorite tile** (`:779-787`): Open in New Tab (`plus.square.on.square`), Copy Link, Share…, —, Remove from Favorites (`star.slash`, destructive).

**Site controls menu** (`slider.horizontal.3` in the pill, `:418-546`): Share…, Copy Link, —, Pin/Unpin Tab, Add to Favorites, Rename Tab…, Change Icon…, Open/Close Split View, —, Back to Pinned URL (pinned), —, Find on Page…, Zoom (N%) ▸ {Zoom In, Zoom Out, Actual Size}, Print…, Export as PDF…, Save Page As…, —, Extensions ▸ (each toolbar action with "name · badge"; only if any installed), Focus ▸ {Focus for 25 Minutes / 50 Minutes / Until I Stop It, or End Focus; —; Focus Settings…} (label "Focus (on)" while active), Site Permissions… (popover, disabled without an origin), —, Morning Briefing (if enabled), Save to Reading Queue, Add Note to This Page…, Summarise This Page, Copy Citation, Developer ▸ (if developer mode: every `DevAction`, JavaScript Console, Viewport Tools), —, History & Bookmarks, Archived Tabs, Settings….

## 3.4 Favorites

* **Click** — `openFavorite` (`SidebarView.swift:757-759`). **Active state** is computed live: the tile is "active" exactly while the selected tab's URL matches it (`FavoriteMatch.matches`); nothing is stored (`:695-705`). The active fill/ring animates with `quick` (0.16 s).
* **Unread dot** — shown when an open tab in the space for that favorite (URL match, else same host) has a title starting "(N) " or containing "Inbox (N)", "Messages (N)", "Chat (N)" (regex `^\(\d[\d,.]*\+?\)\s|\b(Inbox|Messages|Chat)\s\(\d[\d,.]*\+?\)`, case-insensitive). "Song (2019)" does not count (`:792-810`).
* **Drag** — favorites can be dragged (preview = `DragPreview`) and reordered; dropping a tab on a tile inserts before it; on the grid appends. Private tabs are rejected and show no drop zone (`:562-563`, `:651-653`, `:766-768`).

## 3.5 Space bar and spaces

* **Click a space icon** — `selectSpace`; the active plate slides to it (0.30 s), the window tint cross-fades (0.30 s), and the page slides in from the side the space lies on (see §3.6) (`Views/SpaceSwitcher.swift:205-210`, `Views/BrowserWindowView.swift:305`).
* **Space icon context menu** — Space Settings… (`gearshape`), Clear “Profile” Website Data (`trash`), —, Delete Space… (`minus.circle`, destructive, disabled with one space) → alert "Delete “Name”?" / "Its tabs will be closed. Its profile, with its cookies and website data, stays. This can’t be undone." with Delete / Cancel; the alert holds the auto-hide overlay open (`SpaceSwitcher.swift:166-178, 212-225`).
* **Drop a tab on a space icon** — moves it to the top of that space's Today list; the icon scales to 1.12 and fills with the space colour at 22 % while targeted (`:257, :264-267`).
* **Library** — the archivebox button toggles the popover; clicking an archived row restores it into the current space and closes the popover (`:41-43`, `:549-552`).

## 3.6 Command bar

Opening: ⌘T / New Tab row (new-tab mode), ⌘L / click the address pill (current tab), ⌘K, ⇧⌘P (spaces), ⇧⌘A (tab search), ⌥⌘N (opens with "+ "). Each opening gets a new identity, so state resets (`Views/BrowserWindowView.swift:106-112`). Appears with fade + 6-pt drop, 0.18 s ease-out.

* **Focus** — the field is focused on appear (`Views/CommandBarView.swift:136`).
* **Keyboard** — ↓/↑ move the highlight and wrap around (`:53-60, :148-152`); Return activates the highlighted row (or closes when empty) (`:51, :154-171`); Esc closes (`:52`); typing resets the highlight to row 0 (`:137`); the list scrolls to keep the highlight visible (`:109-113`).
* **Pointer** — hover highlights a row only after the pointer has moved more than 3 pt (Manhattan) since the bar opened, and not within **0.25 s** of the last arrow-key move (`:16-23, :93-100`). Click activates. Click on the scrim closes.
* **Activation** — the bar closes first, then: open URL (in a new tab if opened in new-tab mode, else in the current tab), switch tab (`quick` animation), switch space, or run an action (`:154-171`).
* **Empty query** results: up to 5 most-recently-active tabs of the current space (excluding the selected tab and private tabs), the other spaces, and the first 5 actions (`:212-222`).
* **Typed query** results, in this order (`:224-296`):
  1. *Go to* — the typed text if it parses as a URL ("Open website", `arrow.up.right`).
  2. *Search the Web* — "query" / "Search {engine}" — placed here **unless** there is a strong match (a tab whose title or host starts with the query, or such a favorite), in which case it moves to the very end.
  3. *Open Tabs* — fuzzy tab search across all spaces of the current profile, max 6 (`TabTools.search`).
  4. *Favorites* — current space, title/URL contains, max 4.
  5. *Spaces* — name contains (or the query is part of "space").
  6. *Bookmarks* — max 3. 7. *History* — newest first, max 5. URLs already shown above are de-duplicated across groups.
  8. *Notes* (max 3), *Reading Queue* (uncompleted, max 3), *Captured* (non-link captures, max 3).
  9. *Actions* — max 8 matching by title or keywords.
* **"+" capture mode** — a query starting with "+" shows only four rows: Priority / Task / Note / Read later ("Capture a priority…" etc. when empty; the empty "Read later" saves the current page to the Reading Queue) (`:189-207`).
* **Space rows** show "N tabs" and the shortcut ⌃1…⌃9 (`:337-346`). **Tab rows** subtitle "Space · Pinned · Private" or "Switch to tab"; private tabs get `eyeglasses` and no favicon (`:324-335`).

**Full action catalogue** (`:360-540`; shown only when enabled): Reopen Closed Tab ⇧⌘T · New Private Tab ⇧⌘N · Close All Private Tabs · Start Focus — 25 minutes / 50 minutes / until I stop it (or End Focus) · Hide/Show Sidebar ⌘S · Open/Close Split View ⌃⇧= · Pin/Unpin Tab ⌘D · Add to Favorites · Change Tab Icon… · Rename Tab… · Use Page Title · Copy Link ⇧⌘C · Find on Page ⌘F · Picture in Picture ⌥⌘P · Back to Pinned URL ⌥⌘R · Set Pinned URL to This Page · Zoom In ⌘= · Zoom Out ⌘- · Actual Size ⌘0 · Print… ⌘P · Export as PDF… · Save Page As… ⇧⌘S · Reload Page From Origin ⇧⌘R · Morning Briefing ⇧⌘B · Quick Capture… ⌥⌘N · Capture This Page · Save Page to Reading Queue · Add Note to This Page… · Summarise This Page ⌥⌘S · Copy Citation ⌥⌘C · Copy Citation as {each style} · Search Open Tabs… ⇧⌘A · Close Duplicate Tabs… · Save Space as Session… · Restore Session: {name} (5 newest) · *(developer mode)* Open Web Inspector ⌥⌘I, View Page Source ⌥⌘U, JavaScript Console ⌥⌘J, Navigation Diagnostics ⌥⌘L, Viewport Tools ⌥⌘V, Hard Reload, Copy Page Title and URL, Clear Data for This Site… · Show Welcome Tour · Add Extension… · Switch Space… ⇧⌘P · New Space… · Space Settings… · Clear Today’s Tabs · Show Archive · Show History ⌘Y · Import from Arc… · Import from Dia… · Import from ArcX… · Make Wren the Default Browser · Turn Proxy On/Off · Tab Memory ⌥⌘M · Passwords… · Settings… ⌘,.

## 3.7 Peek

* Opens over the current page (triggered from a link — see §4 `BrowserState` peek rules). Scrim click, Esc or ⌘W closes; ⌘O or the expand button turns it into a real tab (`Views/PeekView.swift:3-5, :336-362`). Fade 0.18 s.

## 3.8 Content area

* **Split view** — opened from the site-controls menu, a tab's context menu ("Open in Split View" with that tab), the command bar, or ⌃⇧=. Click a pane's header to focus it; the focused pane's header is darker and its title medium weight. The "x" on the focused pane closes split view; on the other pane it removes that pane (`Views/MainContentView.swift:153-184`).
* **Find** — ⌘F shows the bar (slides down 0.16 s) and focuses the field; typing searches live from the start; Return / ⌘G next, ⇧⌘G previous; Esc or Done hides; "Not found" in red (`:256-301`).
* **Zoom** — ⌘= / ⌘- / ⌘0 show the HUD top-right (fade + scale 0.95, 0.16 s); hovering it keeps it up (`setZoomHUDHovered`) (`:227-254`). The zoom badge in the pill reopens it.
* **Snapshots** — when a tab is asleep or waking, its last snapshot image covers the web view and fades away over 0.2 s once the page is live (`:197-216`).
* **Notices** — short toast text at the bottom (fade + 6 pt rise, 0.16 s).

## 3.9 Drag and drop (`Views/SidebarDragDrop.swift`, `Views/SidebarView.swift`)

**Sources**: tab rows and favorite tiles. The drag carries a plain-text payload `wren-tab:<uuid>` / `wren-favorite:<uuid>` and the app also records the dragged id at drag start, so drops resolve instantly (`SidebarDragDrop.swift:13-52`). Preview: 220 × 32 capsule-ish card, h-padding 12, favicon 16 + title 13 pt, `.regularMaterial` background (Acrylic), radius 8 (`:220-237`).

**Accepted payloads** at every target: sidebar tabs, favorites, URLs, or text that parses as a URL (links dragged from a page or another app open as a new tab) (`:5-11, :56-104`). Internal drags propose *move* (no "+" badge), external ones *copy*; a private tab over Favorites shows *forbidden* (`:170-217`).

**Targets and what they do** (all animate with `standard` 0.22 s):

| Target | Highlight | Result |
|---|---|---|
| Tab row (pinned or Today) | 2-pt accent insertion line above the row | insert before that tab in that section; dropping before a tab in a pinned folder files it in that folder (`SidebarView.swift:984-987`, `SidebarDragDrop.swift:106-126`, `State/BrowserState.swift:1192`) |
| Folder row | fill accent @ 12 % | file at the top of that folder (`SidebarView.swift:906-910`) |
| Pinned section (anywhere, incl. divider) | section fill accent @ 6 %; divider becomes a 2-pt accent @ 70 % line | append to Pinned (unfiled); a Today tab dropped here becomes pinned with its current URL as pinned URL (`:921-928`) |
| Today section / empty list area below | section fill accent @ 6 % | append to Today; a pinned tab dropped here is unpinned (`:949-957`, `:879-882`) |
| Space bar icon | icon scales 1.12, fill space colour @ 22 % | move to the **top** of that space's Today (`Views/SpaceSwitcher.swift:264-267`) |
| Favorites grid | fill accent @ 12 %, dashed outline accent @ 60 % | add the tab's page at the end (tab stays open); a favorite is moved to the end; a URL becomes a favorite named after its host (`SidebarView.swift:651-653`, `SidebarDragDrop.swift:128-142`) |
| Favorite tile | 2-pt accent bar at its leading edge | insert before that tile |
| Empty favorites drop zone | text/stroke turn accent | add as first favorite |
| Private group | — | never a drop target (`SidebarView.swift:962-963`) |

Dropping a **favorite** onto a tab section opens it as a new (unselected) tab there, carrying the favorite's custom icon (`SidebarDragDrop.swift:114-118`). Adding a page that already is a favorite only moves it when an index was given; "Add to Favorites" on an existing favorite does nothing (`State/BrowserState.swift:1338-1350`). Moving a favorite into a space that already has that URL keeps the existing one and drops the moved one (`:1359-1372`).

While any non-private tab is dragged: the favorites grid shows its dashed outline, or the "Drop here to add to Favorites" zone appears if there are none; the empty Pinned hint shows its dashed box (`SidebarView.swift:562-576`, `:1184-1204`). These clear when the drag ends — including a drag dropped nowhere, detected by polling the mouse button every 250 ms (two consecutive "up" readings) or by the next click/key (`State/BrowserState.swift:1231-1302`).

## 3.10 Space switching animations (`State/SpaceSwipeController.swift`, `Views/SidebarView.swift:55-111`)

* **Chosen (click, shortcut, menu)**: the new space's page is placed **32 pt** to the side it lies on (right if its index is ≥ the old one, else left) at opacity 0, then animates to 0 / 1 over `space` 0.30 s ease-in-out (`SidebarView.swift:81-100`, `State/BrowserState.swift:1508`). The window tint cross-fades over 0.30 s; the space-bar plate slides over 0.30 s. With Reduce Motion: instant.
* **Two-finger swipe over the sidebar** (trackpad only; over the page the gesture remains back/forward):
  * Ignored until movement > **6 pt**; it is horizontal if |x| > 1.3 × accumulated |y|, otherwise the list scrolls normally (`SpaceSwipeController.swift:379-383`).
  * While tracking, the current page and the neighbour's page (placed one sidebar-width away) follow the fingers 1:1, clamped to one page; past the first/last space the movement is rubber-banded: `x / (1 + |x|/60) × 0.6` (`:384-386, :465-472`). The window tint blends toward the neighbour's colour in proportion (`Views/BrowserWindowView.swift:308-313`).
  * Release commits if moved > **30 %** of the width, or flicked faster than **350 pt/s** in the swipe direction (a fast flick back cancels); a pause > **80 ms** before lifting counts as no flick. Velocity is smoothed `v = 0.5·v + 0.5·dx/dt` with dt ≥ 4 ms (`:298-305, :376-377, :397-404`).
  * Commit: slide the rest of the way with ease-out **0.24 s**, haptic "alignment" tick, then switch space without animation; a 0.6 s fallback guarantees completion. Cancel: spring back with `standard` 0.22 s. Momentum scroll events after a swipe are swallowed; new swipes wait until the settle ends (`:405-448`).

# 4. Operation

## 4.1 Data models (`Models/`)

### `BrowserTab` (`Models/Tab.swift`) — runtime object
| Field | Type | Persisted | Meaning |
|---|---|---|---|
| `id` | UUID | yes | |
| `isPrivate` | Bool | never saved | uses the shared ephemeral store (`:9-11`) |
| `url`, `title`, `faviconURL` | | yes | |
| `isPinned` | Bool | by list membership | un-pinning clears `pinnedURL` (`:16-18`) |
| `pinnedURL` | URL? | yes (pinned only) | page a pinned tab resets/unloads to (`:19-20`) |
| `folder` | String? | yes | pinned-folder name (folders exist only as names on pinned tabs) |
| `customIcon` / `customIconColor` | String? | yes | emoji or SF Symbol / "#RRGGBB" tint for symbols |
| `customTitle` | String? | yes | user name; page title keeps updating underneath |
| `isLoading`, `progress`, `loadIndicator`, `canGoBack/Forward` | | no | |
| `zoom` | Double | yes (omitted at 1) | |
| `snapshot`, `showSnapshotOverlay` | | no | JPEG snapshot while asleep/waking |
| `passwordPrompt` | | no | "Save password?" offer |
| `webView` | WKWebView? | no | nil = asleep (`:108`) |
| `scrollY`, `savedInteractionState`, `lastActive` | | yes | scroll, opaque WebKit session state, last use |
| `activeDownloads`, `adoptsRedirectedPinnedURL`, `autoPictureInPicture` | | no | |

* `displayTitle` = custom title, else `pageTitle` (= title, else URL host, else "New Tab") (`:131-140`).
* `hasLeftPinnedURL` — pinned and current page ≠ pinned page by `samePage`, which ignores the fragment, trailing slashes, host case, "www.", and http↔https; the query **is** compared (`:111-129`).
* `record` (persisted form) uses the live web view's URL and interaction state when awake (`:90-106`).

### `Space` (`Models/Space.swift`)
* Fields: `id`, `name`, `colorHex`, `icon` (SF Symbol name or one emoji), `profileID`, `pinnedTabs`, `tabs` (Today), `selectedTabID`, `favorites: [Bookmark]`, `privateTabs` (memory only) (`:19-29`).
* **Palette** (8): `#7C5CFF` violet, `#FF5C8A` pink, `#FF8A3D` orange, `#F5C542` yellow, `#3DD68C` green, `#2EB8E6` cyan, `#5C7CFF` blue, `#8E8E93` grey (`:7`).
* **Default icons** (handed out in order, never repeating while possible): sparkles, leaf.fill, flame.fill, bolt.fill, moon.stars.fill, paintpalette.fill, cup.and.saucer.fill, mountain.2.fill, atom, tortoise.fill, hare.fill, drop.fill (`:10-13`). Generic legacy icons person.fill, graduationcap.fill, circle.fill are replaced on launch (`:16`).
* `allTabs` = pinned + Today + private (`:77`). `pinnedFolders` = folder names in first-appearance order (`:88-97`). The saved `selectedTabID` is nil if it points at a private tab (`:70-71`).

### `Profile` (`Models/Profile.swift`)
* `id` (also the `WKWebsiteDataStore` identifier), `name`, `arcProfile` (source Arc profile dir if imported) (`:8-20`). Data store created lazily with the current proxy configuration (`:33-39`). Profiles have no switcher: the current space decides (`:4-6`).

### Records (`Models/Records.swift`)
* `TabRecord` (`:4-23`), `ProfileRecord` (`:25-30`), `SpaceRecord` (`:32-46`; `favorites` nil before v3; legacy `dataStoreID`, `arcProfile`), `SessionRecord` version **3** (`:48-59`).
* `SessionRecord.normalized()` (`:66-111`) guarantees ≥ 1 profile ("Default") and ≥ 1 space ("Personal", palette[0], icons[0]); migrates v1 per-space data stores into profiles named after the space; moves v1/v2 global favorites into the selected space (no duplicates).
* `Bookmark` — id, title, url, folder, customIcon, customIconColor (`:114-121`). Used both for favorites (per space) and bookmarks (global).
* `HistoryEntry` — id, url, title, date, profileID (`:123-130`).
* `ClosedReason` — closed "Closed", archived "Archived", tidied "Tidied", cleared "Cleared", inactive "Unused for a while" (`:133-145`).
* `ArchivedTab` — id, title, url, faviconURL, spaceName, archivedAt, customIcon/Color/Title, tabID, spaceID, reason, wasPinned (`:149-164`).

## 4.2 Central state and lifecycle (`State/BrowserState.swift`)

`BrowserState` is the single `@MainActor` view model; every tab/space mutation goes through it (`:20-22`).

### Derived state
* **Current space** = the space whose id is `selectedSpaceID`, else the first space (`:193-195`). **Selected tab** = the current space's `selectedTab` (`:197`).
* **Current profile** is always the current space's profile (`:211`). Every space points at an existing profile; there is always ≥ 1 profile (`:213-216`).
* **Favorites** belong to a space; there is no global list (`:207-208`).
* **Visible tab** = selected tab of the current space, or its split partner (`:284-288`).
* **History** shown = only the current profile's entries (`:226-230`).

### Start-up (`:292-314`)
On first appearance of the window: archive stale Today tabs → start extensions (before any web view) → wake the selected tab → start the sleep manager → start Screen Time tracking (goal reminder posts a notification) → launch the Briefing if due → show onboarding on first run → schedule the automatic update check → start the two-finger swipe controller → start the full-screen-escape helper → start the drag-end monitor → load the content-blocker rule list asynchronously and apply it.

Restore (`:316-338`): `isNewInstall = !Persistence.hasSavedData`; load `session.json` (or an empty session that `normalized()` turns into a "Default" profile + "Personal" space), give generic-icon spaces distinct icons, load `history.json` (entries without a profile are assigned to the first profile), `bookmarks.json`, `archive.json`.

### Saving (`:513-554`)
* `scheduleSave()` debounces **1.0 s** then writes asynchronously (`:513-521`).
* `saveNow` always writes `session.json`; `history.json`, `bookmarks.json`, `archive.json` only when their dirty flag is set (`:537-554`).
* Renames and custom-icon changes save immediately (not debounced) (`:1072-1073`, `:1108-1109`).
* On quit: synchronous save, flush Screen Time, flush the workspace store (`App/WrenApp.swift:66-70`).
* `session.json` contents: version, profiles, spaces (each with tabs and favorites), `selectedSpaceID`, an always-empty legacy `favorites` array, `sidebarVisible` (`:523-535`).

### Web view configuration (`:560-579`, `:614-625`)
* Data store: the profile's persistent store, or the shared ephemeral private store.
* AirPlay allowed; element fullscreen on; fraudulent-site warning on; content mode **desktop**; UA suffix `"Version/18.0 Safari/605.1.15"`.
* Content-blocker rule list added when blocking is on. For non-private tabs only: extension controller and password-autofill script. Permission bridge script for all.
* Back/forward swipe gestures on; pinch magnification on; Web Inspector only in Developer Mode.

### Tab lifecycle
* **New tab** (`:778-790`): inserted at the **top** (index 0) of Today, titled with the URL host or "New Tab"; selected if the space is current, otherwise woken in the background.
* **Links with target=_blank / window.open** (`:792-816`): new Today tab at index 0 in the opener's space (private opener → private tab appended to the Private group), and selected.
* **Open** (`:818-824`): in a new tab if asked or if there is no selected tab, else navigate the selected tab.
* **External links** (default-browser, "Open With") (`:828-836`): only http(s) and local `.html/.htm/.xhtml` files; activates the app and opens a new tab.
* **Select** (`:744-775`): closes any Peek; hides the find bar if switching away; stamps `lastActive` and snapshots the previous tab; switching to a tab in another space switches space and drops split view; selecting the split partner swaps pane roles; wakes the tab; returns its video from auto-PiP; auto-PiPs the now-hidden previous/split tab; notifies extensions; resets the summary; schedules a save.
* **Close** (`:863-897`): archives (except private / blank / about:) via `recordClosed`; pushes onto the reopen stack (max **50**, `:889`); detaches the web view; selects the tab now at the same index in Today (or nothing if Today is empty — pinned tabs are not auto-selected) (`:992-997`).
* **⌘W** (`:852-860`): closes the Peek if one is open; a **pinned** tab is *unloaded* (kept pinned, web view freed, and if it had wandered off its pinned URL it is reset to it); a Today tab closes; with no tab, closes the window.
* **Unload** (`:970-990`): frees the web view and snapshot; resets a wandered pinned tab to its pinned URL (title = host, scroll 0, site zoom re-applied).
* **Reopen closed** ⇧⌘T (`:1014-1031`): pops the stack, removes the matching Archive entry, re-inserts at the old index (pinned or Today) in its original space (or current), selects it.
* **Duplicate** (`:1033-1040`): new tab (private if the source is) with the same URL, custom icon, colour and title.
* **Rename** (`:1066-1074`): empty or equal to the page title clears the custom title; trimmed, max **200** characters.
* **Custom icon** (`:1094-1110`): emoji or SF Symbol; tint is kept only for symbols; favorites in the same space with a matching URL take the same icon.
* **Pin / unpin** (`:1112-1127`): pinning appends to Pinned and records `pinnedURL = url`; unpinning clears the folder and inserts at the top of Today. Private tabs can't be pinned.
* **Reset pinned** (`:1132-1147`): selects the tab if it is in the current space and not visible, then loads `pinnedURL`; "Set Pinned URL to This Page" stores the current URL.
* **Move** (`:1169-1209`): single entry point for drag-drop and "Move to Space": removes from source, sets pinned state (dropping into Pinned records `pinnedURL`), inherits the anchor's folder when pinned, inserts before the anchor (or appends). Across spaces: drops split; if the profiles differ the web view is detached (session state saved) so the page reloads with the target profile's cookies; if the moved tab was selected in the current space, the source selects its first Today (else first pinned) tab.
* **Tab navigation** (`:1304-1320`): next/previous wraps through `space.allTabs` (pinned, then Today, then private); ⌘1…⌘8 select by index, **⌘9 always selects the last tab**.

### Private tabs (`:899-966`)
* ⇧⌘N appends a private tab to the space's Private group; with no URL it shows the private start page (`:907-917`).
* All private tabs share one **non-persistent** data store, created with the first and dropped with the last (also the private summary and private downloads are forgotten) (`:250-274`).
* Closing a private tab leaves no Archive entry and nothing for ⇧⌘T; selection moves to the next private tab, else the first Today tab (`:921-940`). "Close All Private Tabs" closes them in every space (`:943-966`).
* Private tabs never sleep, are never snapshotted, never recorded in history, never Peek (a link from one opens another private tab), never favorited/pinned/moved, never zoom-remembered (`:658`, `:702`, `:1434`, `:2107-2110`, `:1332`, `:1114`, `:1170`, `:1961-1966`).

### Sleeping (`:633-721`, `State/TabSleepManager.swift`)
* **Wake** (`:633-649`): sets `lastActive`; if no web view: creates one for the tab's profile, shows the snapshot overlay if a snapshot exists, restores WebKit interaction state if saved, else loads the URL and remembers the scroll position to restore (pinned tabs on their pinned URL adopt server redirects as their new pinned URL).
* **Sleep** (`:655-680`): never for private or visible tabs; refused while downloading, capturing camera or mic, in fullscreen, playing media, or in Picture in Picture. Records `window.scrollY`, saves interaction state, and detaches the web view.
* **Snapshot** (`:701-721`): taken of the tab being left (not private, on screen, not loading): width **700** px, JPEG quality **0.6**, encoded off the main thread.

### Archive (`:1552-1628`)
* Preference `archiveAfterHours` (UserDefaults), default **12**; choices 12 h, 24 h, 7 d, 30 d, 0 = never (`:1554-1560`, `Views/SidebarView.swift:1068-1074`).
* At start and on every sleep sweep (every 15–60 s while a window is visible; `State/TabSleepManager.swift:84-86`), every Today (unpinned) tab that is not visible, has no active download and whose `lastActive` is older than the limit is archived with reason `inactive` (`:1564-1585`). Pinned tabs and favorites never auto-archive.
* `recordClosed` (`:1596-1607`) — skips private tabs and tabs with no URL or an `about:` URL; replaces any earlier entry for the same tab id; keeps the newest **2000** entries.
* Restore (`:1611-1622`) — reopens in the space it came from (or the current one), restoring custom icon/title and re-pinning if it was pinned.

### Tidy (`:1643-1713`)
* Per space: duplicate Today tabs (same URL without fragment) are archived with reason `tidied`, keeping the selected one (else the first); never the split partner or a downloading tab. Remaining Today tabs are then grouped by host in first-seen order.
* Feedback text, shown **2.5 s**: "Already tidy", "Grouped tabs by site", "Archived N duplicate tab(s)", "Archived N duplicate(s), grouped by site".

### Spaces and profiles (`:1493-1853`)
* **Select space** (`:1504-1535`): slide direction = trailing if the target index ≥ current, else leading; stamps/snapshots the leaving tab; closes Peek, split, find bar, icon picker and rename; resets the summary; wakes the destination's selected tab; auto-PiPs the hidden tabs.
* Next/previous space stops at the ends (no wrap) (`:1544-1550`).
* **Add space** appends and selects it (`:1716-1722`). **Update** sets name/colour/icon/profile (`:1724-1731`).
* **Change a space's profile** (`:1735-1752`): every non-private tab is unloaded (URL kept, session state, scroll and snapshot dropped) and the visible ones reload under the new profile.
* **Delete space** (`:1754-1769`): requires ≥ 2 spaces; closes its tabs (not archived); selects the previous space; the profile and its data stay.
* **Profiles**: new profile name defaults to "Profile N" (`:1774-1780`); a profile can be deleted only when no space uses it and it isn't the last (`:1791-1793`); deleting removes its history, site permissions, and — 2 s later — its WebKit data store on disk (`:1796-1810`). "Clear Website Data" removes all data types since the beginning (`:1812-1820`).

### Split view (`:1857-1877`)
* `toggleSplit` with no partner picks the first other Today tab, else the first other pinned tab. A split is always within the current space.

### Zoom (`:1939-2008`)
* Steps (Safari's): 50, 67, 75, 80, 90, **100**, 110, 125, 150, 175, 200, 250, 300 %.
* Zoom is remembered **per site** (`SiteZoom`) and applied to every open tab on that site and after each navigation commits; private tabs change only themselves and nothing is stored.
* HUD hides **1.8 s** after the last change unless hovered.

### Print / PDF / Save (`:2012-2088`)
* Print: fit width, automatic vertical pagination, horizontally centred; panel shows paper size, orientation, scaling, preview.
* Export as PDF: save panel, same print path, saved directly.
* Save Page As: `.webarchive`. File names: title with `/ : \ newline` replaced by "-", max 120 chars, "Page" if empty.

### Peek (`:2090-2160`)
* Preference `peekLinksFromPinnedTabs` (default **true**). A link from a **pinned** (non-private) tab to a **different site** (http/https) opens in Peek instead of navigating the pinned tab (`:2096-2101`). Sized `window.open` popups (sign-in windows) are also adopted as a Peek (`:2120-2124`).
* The Peek uses the opener space's profile. Closing: fade (`quick`), stop loading, free the web view after **250 ms** (`:2139-2150`). "Open as Tab" inserts it at the top of Today, keeping its back/forward history (`:2153-2160`).

### Picture in Picture (`:2162-2253`)
* ⌥⌘P toggles PiP on the playing (else largest) video; beeps if there is none.
* Preference `autoPictureInPicture` (default **true**): switching away from a tab whose video is playing **with sound**, not muted, volume > 0, readyState > 2 and at least **200 × 120** px moves it into PiP; coming back returns it inline.

### Find (`:2255-2297`)
* Case-insensitive, wrapping; typing restarts from the top; hiding clears the selection highlight.

### Drag-and-drop bookkeeping (`:1215-1302`)
* The dragged tab/favorite id is recorded at drag start; a drag older than **120 s** is stale (drops fall back to the pasteboard). Because a cancelled drag reports nothing, a watcher checks every **250 ms** and ends the drag after **two** consecutive "mouse button up" readings; any mouse-down or key-down also ends it.

### Command bar state (`:1886-1909`)
* Opening for the current tab pre-fills the current URL; new-tab mode, or no selected tab, starts empty. ⌘T toggles. Closing returns keyboard focus to the page's web view.

### History (`:1428-1491`)
* Max **20,000** entries across all profiles (oldest dropped). A visit to the same URL within **60 s** of the profile's last entry only updates its title. Import merges by (profile, URL, whole-second date). "Clear History" clears only the current profile.

### Bookmarks (`:1407-1426`)
* Global list (not per space), de-duplicated by absolute URL on add.

### Favicons (`Support/Favicons.swift:4-48`)
* In-memory cache only (`NSCache`, **400** images); one in-flight request per URL; failures remembered for the session; plain HTTP fetch with **10 s** timeout, status ≥ 400 = failure. URL: the page's declared favicon, else `{scheme}://{host}/favicon.ico`. No extra web views.

## 4.3 Persistence (`Support/Persistence.swift`)

* Directory: `~/Library/Containers/local.wren.browser/Data/Library/Application Support/Wren/` (sandboxed app's Application Support + `Wren`) (`:3-4, :16-22`). **Windows:** use `%LOCALAPPDATA%\Wren\`.
* Files (JSON, Swift `JSONEncoder` defaults: dates as seconds since 2001-01-01 reference date, `Data` as base64): `session.json`, `history.json`, `bookmarks.json`, `archive.json` (`:6-9`). Also `workspace.json` (Briefing/notes/captures, `State/BrowserState.swift:127-128`).
* Writes are atomic on a serial utility queue; async by default, sync on quit (`:31-47`).
* A new install = none of the four files exists (`:25-29`).
* UserDefaults keys seen so far: `sidebarWidth`, `archiveAfterHours` (12), `tabSleepMinutes` (10), `peekLinksFromPinnedTabs` (true), `autoPictureInPicture` (true), `collapsedFolders.<spaceUUID>`.
* Per-profile storage: cookies, localStorage, IndexedDB and cache live in WebKit's data store keyed by the profile UUID (`Models/Profile.swift:33-39`); history entries are tagged with `profileID`; site permissions are keyed by profile and origin (`State/BrowserState.swift:104-105`). **Windows:** one WebView2 `CoreWebView2Environment` user-data folder per profile (e.g. `%LOCALAPPDATA%\Wren\Profiles\<uuid>`), and `InPrivate` for private tabs.

## 4.4 Sleep and background rules (`State/TabSleepManager.swift`)

* Preference `tabSleepMinutes`, default **10**; 0 = never (`:7-8, :20-23`).
* One repeating timer, interval = `clamp(limit / 4, 15 s, 60 s)` (default 60 s), tolerance = interval / 2 (`:68-77`). The timer exists only while a window is visible and not occluded and the app not hidden; it is removed otherwise and a catch-up sweep runs when visible again (`:25-66`).
* Each sweep: first archives stale Today tabs (§4.2), then sleeps every awake, non-private, non-visible tab whose `lastActive` is older than the limit, subject to the `canSleep` rules (`:79-96`).
* "Sleep all background tabs now" (used by Tab Memory) applies the same rules (`:99-107`).

## 4.5 Load indicator timing (`Support/LoadIndicator.swift`)

* A load shorter than **0.12 s** shows nothing (`:26`).
* Once shown, progress = WebKit's estimate capped at **0.95**, never decreasing, with a **0.08** head start (`:30, :48-57`).
* When the load ends the bar jumps to 1 and is removed after `max(now + 0.2 s, shownAt + 0.35 s)` (`:27-29, :66-75`). Failed/cancelled loads end the same way. A new navigation restarts it.


### Screen Time / Focus / Limits
- `ScreenTimeData { days: [ "YYYY-MM-DD": [host: seconds] ] }` (`Support/ScreenTime.swift:6-9`), file `screentime.json` (`:17`), kept 90 days (`:18`, pruned `:104-109`), saved 30 s after first change (`:111-119`), synchronously on quit via `flush` (`:238-241`). Day key local calendar (`:99-102`); spans split at midnight (`:51-63`).
- Counting (`ScreenTimeTracker`, `:148-307`): counts only when app active, window visible, Mac awake, idle < 300 s (`:161`), page is http/https; credited by `siteHost` (`:259-265`). Each credit capped at 60 s (`:165,279-281`) so a gap never over-counts. Refresh timer 30 s, tolerance 10 (`:294-306`); also refreshes on app activate/resign/hide/unhide, window occlusion/close, Mac sleep/wake (`:189-212`). UserDefaults: screenTimeEnabled, screenTimeGoalMinutes, screenTimeReminders, screenTimeNotifiedDay (`:13-16`). Format: "<1 min", "N min", "H h", "H h M min" (`:130-137`).
- `SiteRules.normalize` (`Support/FocusMode.swift:6-15`): trims, lowercases, strips scheme, path/query/fragment, port, leading `www.`; must contain a dot, only letters/digits/`.`/`-`. `matches` = equal or subdomain (`:18-20`).
- `FocusMode` (`Support/FocusMode.swift:27-133`): keys focusActive, focusEndsAt, focusStartedAt, focusBlockedDomains, focusBlocksSites (default true), focusSilencesNotifications (default true) (`:29-34,55-56`). `start(minutes:)` nil = until stopped (`:78-84`); expires on load and when checked (`:95-100`); `isBlocked` respects per-host allow (`:102-106`); `allow(host:minutes: 10)` in-memory only (`:108-111`); domains sorted, deduped (`:114-120`). Progress fraction for the ring (`:73-76`).
- `UsageLimits` (`:138-235`): keys limitsEnabled (default true), limitsDailyMinutes, limitsSiteMinutes, limitsSuspendedUntil (`:140-143,165`). `suspend(minutes:)` (Continue for 15 min) (`:179-182`). Warning window = min(10 min, 20% of limit) (`:201-203`). Most specific (longest) domain wins (`:208-211`). Verdict: daily first, then site; `.approaching` keeps the smallest remaining (`:215-234`). `PageBlock` = focus(host) | limit(scope) (`:238-241`).

### Workspace (`workspace.json`, `State/BrowserState.swift:128`; `Support/WorkspaceStore.swift`)
- `ReadingItem {id, url, title, savedAt, completedAt?, profileID?}` (`:6-16`); `PageNote {id, key, url, pageTitle, text, createdAt, updatedAt, profileID?}` (`:19-28`); `CaptureItem {id, kind: note|task|priority|link, text, url?, createdAt, doneAt?, profileID?}` with symbols note.text / checkmark.circle / flag / link (`:31-63`); `SavedSession {id, name, savedAt, profileID?, entries:[{url,title,spaceName,spaceID?,pinned}]}` (`:66-80`); `FeedSource {id,url,title?}`, `FeedItem {id,title,link,published?,feedID,source}`, `FeedCacheEntry {items, fetchedAt, error?}` (`:83-105`); `WorkspaceData {reading, notes, captures, sessions, feeds, feedCache}` (`:107-114`).
- `PageIdentity.key` (`:118-149`): http/https only, scheme-insensitive, drops `www.`, fragment, trailing slash, tracking params (`utm_*`, `mc_*`, `pk_*`, fbclid, gclid, msclkid, igshid, ref_src). Used for duplicates, notes, saved pages.
- Store save debounce 0.5 s on a utility queue; flush at quit (`:354-366`). Reading queue dedupes by page (`:175-188`), sorted unread newest first then completed (`:201-212`). Priorities: open, oldest first, max 3 shown (`:288-292`). Feed items newest first, max 30 (`:346-350`). Empty note text deletes the note (`:229-251`).
- Feeds (`Support/FeedService.swift`): stale after 30 min, manual cooldown 60 s, max 2 MB, ephemeral session, no cookies, User-Agent "Wren", request timeout 15 s, 30 items per feed (`:126-128,145-152,191`).
- BriefingSettings keys/defaults (`Support/DayAgenda.swift:7-37`): briefingEnabled true, briefingAutoShow false, briefingShowFeed true, briefingCalendar false, briefingReminders false, developerMode **true**; once per day via briefingLastShownDay (`:45-51`). DayAgenda via EventKit, max 12 events/reminders (`:141,148`).

### App packaging
- Bundle id `local.wren.browser` (`project.yml:71`), macOS 15.0+ (`project.yml:12`; `Wren/Info.plist:55`), version 1.0 build 1; registers http/https URL schemes and HTML documents as a viewer (`Wren/Info.plist:9-18,44`), usage strings for camera/mic/location (`:57+`). Sandboxed with network client, camera, mic, location, Downloads read-write, user-selected files read-write, and /Applications read-write (for in-place updates) (`Wren/Wren.entitlements:5-25`).


## 4.6 Every file on disk

All files are in the app's data directory (§4.3) unless marked otherwise.

| File | Format | Contents | Source |
|---|---|---|---|
| `session.json` | JSON, version 3 | profiles, Spaces, tabs, favorites, folders, selection | `Support/Persistence.swift:6-9` |
| `history.json` | JSON | history entries tagged with profile | `Support/Persistence.swift:6-9` |
| `bookmarks.json` | JSON | global bookmarks | `Support/Persistence.swift:6-9` |
| `archive.json` | JSON | archived tabs (≤ 2000) | `Support/Persistence.swift:6-9` |
| `workspace.json` | JSON | Reading Queue, notes, captures, saved sessions, feeds and their cache | `State/BrowserState.swift:128` |
| `screentime.json` | JSON | seconds per host per day, 90 days | `Support/ScreenTime.swift:17-18` |
| `sitepermissions.json` | JSON | profile → origin → permission → allow/deny | `Support/SitePermissions.swift:81` |
| `extensions.json` and `Extensions/<id>/` | JSON + copied extension files | installed extensions | `Web/ExtensionManager.swift:58,80` |
| WebKit data store per profile UUID | WebKit-managed | cookies, storage, cache | `Models/Profile.swift:33-39` |
| Login Keychain, internet passwords | Keychain | saved site passwords | `Web/PasswordManager.swift:61-66` |
| Keychain `local.wren.summaries` / `anthropic-api-key` | Keychain | Anthropic key | `Support/PageSummary.swift:453-454` |
| Keychain `Wren Proxy` / `proxy` | Keychain | proxy password | `Support/ProxySettings.swift:20-21` |
| `~/Downloads/` | files | downloads, no prompt | `Web/DownloadManager.swift:127-138` |

Save timing:
- Session: 1.0 s debounce (§4.2 "Saving").
- Workspace: 0.5 s debounce (`Support/WorkspaceStore.swift:354-366`).
- Screen Time: 30 s after the first change (`Support/ScreenTime.swift:111-119`).
- All are flushed synchronously on quit (`App/WrenApp.swift:60-72`).

## 4.7 Every preference key (UserDefaults → Windows `settings.json`)

| Area | Keys and defaults |
|---|---|
| Layout and tabs | `sidebarWidth` 264, `tabSleepMinutes` 10, `archiveAfterHours` 12, `peekLinksFromPinnedTabs` true, `autoPictureInPicture` true, `collapsedFolders.<spaceUUID>`, `siteZoomLevels` {} (`Support/SiteZoom.swift:16`) |
| Search, blocking, passwords | `searchEngine` google (`Support/SearchEngine.swift:9`), `contentBlockerEnabled` true (`Web/ContentBlocker.swift:8`), `passwordsEnabled` true, `passwordsNeverSave` [] (`Web/PasswordManager.swift:24-25`) |
| Screen Time | `screenTimeEnabled` true, `screenTimeGoalMinutes` 0, `screenTimeReminders` false, `screenTimeNotifiedDay` (`Support/ScreenTime.swift:13-16`) |
| Limits | `limitsEnabled` true, `limitsDailyMinutes` 0, `limitsSiteMinutes` {}, `limitsSuspendedUntil` (`Support/FocusMode.swift:140-143`) |
| Focus | `focusActive`, `focusEndsAt`, `focusStartedAt`, `focusBlockedDomains`, `focusBlocksSites` true, `focusSilencesNotifications` true (`Support/FocusMode.swift:29-34`) |
| Briefing and developer | `briefingEnabled` true, `briefingAutoShow` false, `briefingLastShownDay`, `briefingShowFeed` true, `briefingCalendar` false, `briefingReminders` false, `developerMode` true (`Support/DayAgenda.swift:7-37`) |
| Summaries and citations | `summaryProvider` local, `summaryCloudEnabled` false, `summaryOllamaURL` `http://127.0.0.1:11434`, `summaryOllamaModel` "", `summaryAnthropicModel` `claude-haiku-5-5` (`Support/PageSummary.swift:503-532`); `citationStyle` mla9 (`Support/Citation.swift:19`) |
| Proxy | `proxyEnabled`, `proxyKind`, `proxyHost`, `proxyPort`, `proxyUsername` (`Support/ProxySettings.swift:15-19`) |
| Updates | `updatesCheckAutomatically` true, `updatesLastCheck`, `updatesSkippedVersion` (`Support/UpdateChecker.swift:375-377`) |
| Welcome Tour | `onboardingCompleted`, `onboardingLastStep`, `onboardingOutcome` (`Views/OnboardingView.swift:225-227`) |

## 4.8 Networking: every outbound connection

Wren makes no background requests except those listed. There are no timers for feeds, and no telemetry.

| What | When | Endpoint | Limits | Source |
|---|---|---|---|---|
| Web pages | user navigation | any (through the proxy if one is set) | WebKit | `Web/WebViewRepresentable.swift` |
| Favicons | a row needs an icon | the page's declared icon, else `/favicon.ico` | 10 s timeout, 400-item cache | §4.2 "Favicons" |
| Update check | 5 s after launch if ≥ 24 h since the last check; or manually | `api.github.com/repos/Vihaancoding/Wren/releases/latest` | 20 s timeout, 2 MB cap | `State/BrowserState+Updates.swift:11-18`, `Support/UpdateChecker.swift:426-459` |
| Update download | user clicks Download or Update | GitHub release assets (this repo only) | 30 s request timeout, 30 min resource timeout, 1 GB cap, SHA-256 or Ed25519 check | `Support/UpdateChecker.swift:155,190,466-467` |
| Feeds | feed added; Briefing opens with data > 30 min old; refresh (60 s cooldown) | the feed URL | ephemeral session, no cookies, User-Agent "Wren", 15 s timeout, 2 MB cap, 30 items | `Support/FeedService.swift:126-191` |
| Summaries (local) | ⌥⌘S | Ollama (default loopback) | 5 s probe, 120 s generation | `Support/PageSummary.swift:262-318` |
| Summaries (cloud) | ⌥⌘S, only when enabled and a key is saved | `api.anthropic.com/v1/messages` | 60 s timeout, max_tokens 4000 | `Support/PageSummary.swift:366-425` |
| Proxy test | "Test" in Settings › Proxy | the proxy host:port, TCP connect | 5 s | `Support/ProxySettings.swift:88` |

The update check and Summaries do not use the browsing proxy. Open pages keep their connections until they are reloaded (§1.13 "Proxy").

Calendar and Reminders are read locally through EventKit (`Support/DayAgenda.swift`).

## 4.9 Thresholds and timers (summary)

**Tabs and archive**

| Value | Meaning | Source |
|---|---|---|
| 1.0 s | session save debounce | §4.2 |
| 50 | closed-tab reopen stack | §4.2 |
| 2000 | archive entries kept | §4.2 |
| 20,000 | history entries kept | §4.2 |
| 60 s | history dedupe window for the same URL | §4.2 |
| 12 h | auto-archive age | §4.2 |
| 10 min | tab sleep age | §4.4 |
| `clamp(limit/4, 15 s, 60 s)` | sleep sweep interval | §4.4 |
| 700 px, JPEG 0.6 | tab snapshot | §4.2 |
| 2.5 s | Tidy feedback shown | §4.2 |
| 120 s | drag counted as stale | §4.2 |
| 250 ms × 2 | drag-end poll | §4.2 |

**Peek, zoom, swipe, loading**

| Value | Meaning | Source |
|---|---|---|
| 250 ms | Peek web view freed after close | §4.2 |
| 1.8 s | zoom HUD hides after | §4.2 |
| 6 pt, 1.3 ratio | swipe decision threshold | §3.10 |
| 30 % or 350 pt/s | swipe commit | §3.10 |
| show 0.12 s, min 0.35 s, complete 0.2 s, cap 0.95 | load indicator | §4.5 |

**Toasts and the auto-hide sidebar**

| Value | Meaning | Source |
|---|---|---|
| 2.4 s | toast notice | `State/BrowserState+Workspace.swift:65` |
| 6 pt | auto-hide hot zone | §3.1 |
| 200 ms | auto-hide close delay | §3.1 |

**Screen Time, limits and Focus**

| Value | Meaning | Source |
|---|---|---|
| 300 s | Screen Time idle limit | `Support/ScreenTime.swift:161` |
| 60 s | credit cap per tick | `Support/ScreenTime.swift:165` |
| 30 s | Screen Time tick | `Support/ScreenTime.swift:296` |
| 90 days | Screen Time retention | `Support/ScreenTime.swift:18` |
| `min(10 min, 20 % of limit)` | limit warning window | `Support/FocusMode.swift:201-203` |
| 15 min | "Continue" after a limit | §1.13 |
| 10 min | Focus allow-site | `Support/FocusMode.swift:108` |
| 25 / 50 min | Focus presets | `Views/FocusSettingsView.swift:33-34` |

**Passwords, feeds, summaries, updates**

| Value | Meaning | Source |
|---|---|---|
| 60 s | copied password cleared | §1.13 |
| 10 min | two-step sign-in username memory | `Web/PasswordManager.swift:118` |
| 30 min | feed staleness | `Support/FeedService.swift:126` |
| 12,000 chars | summary input | `Support/PageSummary.swift:11` |
| 3 × 240 chars | summary output | `Support/PageSummary.swift:145-146` |
| 50 | summary cache entries | `Support/PageSummary.swift:618` |
| 24 h | update check interval | `Support/UpdateChecker.swift:379` |

# 5. Feature modules in detail

## 5.1 Updates
- Card (`Views/UpdateViews.swift:6-27`): bottom-trailing, padding 16, fades (`.opacity`) with `DS.Motion.surface`; hidden while Welcome Tour or command bar is open (`:10-13`). Card (`:31-75`): width 340, padding 16, VStack spacing 12, floatingSurface shadow 28. Header: `arrow.down.circle` 20pt regular tint in 36×36, title "Wren X is available" 17 semibold, close `xmark` (inline size, semibold, textSecondary, pillButton square, tooltip "Close (Wren reminds you again later)") hidden while busy (`:77-105`). Notes body textSecondary ≤6 lines (`:44-51`); "Release Notes on GitHub" link (`:52`); footnote textTertiary about Gatekeeper "Open Anyway" (`:37,57-61`).
- Phases (`:108-132`): idle → "Skip This Version" | spacer | "Later" | prominent "Update and Restart" (in-place), "Download" (dmg+sha256), or "View Release" (`:134-163`); downloading "Downloading… N%" with determinate bar + Cancel (`:113,165-188`); "Checking the download…", "Opening the installer…" indeterminate; installing "Installing. Wren restarts in a moment…" (`:122`); opened: green `checkmark.circle.fill` + drag-to-Applications text, "Show in Finder", prominent "Done" (`:190-214`); failed: orange `exclamationmark.triangle.fill` + message, "Later", prominent "Retry" (`:216-238`). VoiceOver announcements per phase (`:249-262`).
- Settings › General › Updates (`:266-327`): "Check for updates automatically" (default on), "Current version", "Check Now"/"Checking…", "Show Update", status ("You're up to date", "Version X is available", "Couldn't check: …"), "Last checked <relative>", privacy note "Wren contacts GitHub (api.github.com)…" (`:270`), explanation of in-place vs disk image; automatic checks at most once a day.
- Logic: automatic check 5 s after launch (`State/BrowserState+Updates.swift:11-18`), only if enabled and ≥24 h since last (`Support/UpdateChecker.swift:379,417`; `Support/UpdateController.swift:107`); lastCheck recorded before the request (`Support/UpdateController.swift:113-115`); skipped version not offered automatically (`:133-135,161-166`); "Later" hides until next automatic check (`:153-159`). Menu "Check for Updates…" always reports via NSAlert: "You're up to date" / "Couldn't check for updates" / "Already checking for updates" / card waits note (`State/BrowserState+Updates.swift:23-46`). Endpoint `https://api.github.com/repos/Vihaancoding/Wren/releases/latest`, timeout 20 s (`Support/UpdateChecker.swift:426-429`); fetch cap 2 MB (`:459`); dmg cap 1 GB (`:155`); download request timeout 30 s, resource 30 min (`:466-467`); dmg must have a matching `.sha256` asset (`:136-145,167-168`), mismatch deletes it (`:263-283,338`). In-place install needs signed zip (Ed25519, `Support/UpdateSigning.swift:4-28`) and app in /Applications or ~/Applications writable (`Support/UpdateInPlace.swift:36-40`). Keys updatesCheckAutomatically / updatesLastCheck / updatesSkippedVersion (`Support/UpdateChecker.swift:375-377`).

## 5.2 Welcome Tour (onboarding)
- Shown on a brand-new install, never in UI tests; once finished/skipped never again on its own; updates from older versions are marked `existingInstall` without showing (`State/BrowserState+Onboarding.swift:19-26`). Replay from Help › Welcome Tour or command bar (`:29-31`). Keys onboardingCompleted / onboardingLastStep / onboardingOutcome (`Views/OnboardingView.swift:225-227`); outcomes finished/skipped/escaped/imported/existingInstall (`:212-223`). Step not restored; quitting mid-tour restarts it (`State/BrowserState+Onboarding.swift:16-18`).
- Paths (`Views/OnboardingView.swift:198-204`): newUser = welcome, commandBar, pinTab, summarise, ready; arc = welcome, importArc, ready; tips = sidebar, spaces, peekAndSplit, research, briefing, privacy.
- Step symbol/title/lead/detail/shortcuts (`:59-186`): welcome `hand.wave` (app icon shown instead, 36×36, `:415-420`) "Welcome to Wren"; commandBar `magnifyingglass` "Go anywhere from one box" (⌘T, ⌘K); pinTab `pin` "Pin what you keep coming back to" (⌘D); importArc `square.and.arrow.down` "Bring your Arc, Dia or ArcX setup across"; ready `checkmark.circle.fill` "You're all set"; sidebar `sidebar.left` (⌘S, ⇧⌘T); spaces `square.grid.2x2` (⌃1…9, ⇧⌘P, Swipe); peekAndSplit `rectangle.split.2x1` (⇧-click, ⌘O, ⌃⇧=); privacy `lock.shield` (⇧⌘N, ⌘,, ⌘Y); summarise `list.bullet.rectangle` (⌥⌘S); research `quote.bubble` (⌥⌘N, ⌥⌘C); briefing `sun.horizon` (⇧⌘B).
- Card (`:289-385`): bottom-trailing, outer padding 16, width 340, inner padding 16, VStack spacing 12, floatingSurface shadow 28, focusable; Return = primary action (`:378-381`); focus moves to card 250 ms after appearing (`:296-300`). Header: 36×36 artwork (symbol 20 regular tint), title 17 semibold, close `xmark` (Esc unless command bar/find/Peek open, `:285-287,398-407`). Body: lead 14 pt textPrimary, detail body textSecondary, shortcut rows (key chip: shortcut font, padding h 8, min 56×22, fill, radius 6; label body textSecondary, `:476-493`), Try-it row (`hand.point.up.left` accent → `checkmark.circle.fill` green; padding 12; fill; radius 8, `:495-512`); content crossfades per step (`:359-360`).
- Welcome choices (`:431-474`): "New to Wren" / "Try the two things that matter most" (`sparkles`), "Coming from Arc, Dia or ArcX" / "Import your bookmarks, history and more" (`arrow.down.circle`); icon 15 pt tint width 22, title rowEmphasized, subtitle secondary, `chevron.right` micro semibold tertiary; padding h12 v8, fill, radius 8.
- Progress dots 6×6 (current textPrimary, others textTertiary 40%), spacing 8; "Tried N of M" (`:515-539`). Buttons (`:542-571`): left "More Tips" (welcome/ready) or "Back"; right prominent "Start Browsing" / "Open a New Tab" / "Skip This Step" (untried) / "Next" / "Done"; import step shows "Continue" plus "Import from Arc…" (prominent), "Import from Dia…", "ArcX…" (`:641-653`). Summarise step "Set Up Summaries…" opens Settings (`:346-352`); ready step "Make Wren My Default Browser" (`:353-357`) and footnote "You can replay this tour any time from Help › Welcome Tour." (`:365-370`).
- Try-it detection: command bar opens, summary panel opens, a new pinned tab appears → auto-advance with the done message (`:306-312,607-623`). Step changes animate `DS.Motion.standard`; closing uses `DS.Motion.surface` (`:591,602,663`). Esc close counts as `escaped` (`:656-658`).

## 5.3 History window (⌘Y) (`Views/HistoryView.swift`)
- Sections History / Bookmarks / Archived (`:5-17`), segmented picker width 300, "Search" rounded field width 220, padding 12, divider (`:29-45`). Window min 560×360 (`:78`). Footer padding 10, caption secondary: "N entries in the “Profile” profile" / "N bookmarks" / "N archived tabs · unused Today tabs move here instead of closing" (`:84-90`).
- History list (`:166-213`): max 600 rows newest first (`:25,136-146`), multi-select; row `clock` secondary, title (or URL) + URL caption, date "MMM d, h:mm" caption; context menu "Open in New Tab"/"Open N in New Tabs", "Copy Link" (single), "Delete from History"/"Delete N from History"; double-click/Return opens; Delete key deletes. Footer "Delete N Selected" + "Clear History…" → confirmation "Clear the browsing history of the “Profile” profile?" → "Clear History" (`:60-81`). Empty: `clock` "No history yet" / "Pages you visit in this profile appear here."; search miss `magnifyingglass` "No matches".
- Bookmarks (`:215-249`): `bookmark` icon, title, "folder — url" caption; double-click opens; context "Open in New Tab", "Copy Link", "Delete Bookmark". Empty `bookmark` "No bookmarks" / "Import them from Arc with File › Import from Arc…".
- Archived (`:102-134`): newest first; filter title/URL/space; row 16-pt tab icon, title, "Space · host" caption, archived date, borderless "Restore"; double-click restores. Footer "Clear Archive". Empty `archivebox` "Nothing archived yet" / "Today tabs you haven’t used for a while move here instead of disappearing. Pinned tabs are never archived."

## 5.4 Import windows
- **Arc** (`Views/ArcImportView.swift:3-113`, window min 560×600 `:106`): heading "Import from Arc" title2 semibold + "…Nothing is uploaded anywhere." (`:12-15`). 1 · folder row: `folder.badge.questionmark` (secondary) → `checkmark.circle.fill` (green), path monospaced callout middle-truncated (default text `~/Library/Application Support/Arc`), "Choose Arc Folder…" (`:19-33`). 2 · toggles "Spaces, pinned tabs, folders, favorites and open tabs (StorableSidebar.json)", "Bookmarks", "History (database is copied first, so Arc can stay open)", prominent "Import" (`:35-48`). 3 · orange header `exclamationmark.shield` "Optional, sensitive: passwords & cookies": "Import Passwords & Cookies…" (uses "Arc Safe Storage" Keychain key), "Import Passwords CSV… (safer)" (`:50-68`). Status with small spinner (`:70-78`); Summary with `checkmark.circle` (imported), `arrow.uturn.right.circle` secondary (skipped), `xmark.octagon` red (errors) (`:80-95`); "Not imported — …" bullets (`:97-103`).
- Sensitive confirmation sheet (`:116-170`): width 500, padding 24, spacing 14; orange `exclamationmark.shield.fill` title3 semibold "Import passwords and cookies from <Browser>"; five bullet explanations (callout); toggles "Passwords → macOS Keychain", "Cookies → each space’s website data (stay signed in)", "I understand the risks" (semibold); Cancel (Esc) / Import (Return, disabled until understood and ≥1 kind).
- **Dia** (`Views/DiaImportView.swift`, min 560×600): same layout; folder `~/Library/Application Support/Dia`; profile toggles when >1 profile (`:35-45`); 2 · Bookmarks & History only, into the current Space's profile; "Spaces and open tabs can’t be imported." (`:48-63`); sensitive section with `DiaImporter.keychainItem` (`:65-83`).
- **ArcX** (`Views/ArcXImportView.swift`, min 560×560): folder `~/Library/Containers/local.arcx.browser/…/ArcX`, "Found N spaces, N bookmarks and N history…" (`:28-46`); 2 · toggles Spaces/pinned/open/favorites, Bookmarks, History; same-name Spaces merged, duplicates skipped (`:48-62`); 3 · `key` "Saved passwords" "Import ArcX Passwords…" (Keychain prompt per item) (`:64-74`); 4 · orange "Website logins (cookies)" with WebKit folder chooser and "Import ArcX Cookies…" → confirmation "Import ArcX’s cookies?" (`:76-97,124-129`).

## 5.5 Morning Briefing (⇧⌘B) — dark "HUD" design
- Tokens (`Support/HUD.swift:7-33`): background rgb(0.030,0.040,0.085); backdrop linear TL→BR rgb(0.045,0.065,0.170)→(0.100,0.050,0.210)→(0.020,0.100,0.160); panel (0.070,0.082,0.104), panelRaised (0.098,0.112,0.140); line white 10%, lineStrong white 20%; cyan (0.24,0.86,0.98) ≈ #3DDBFA; violet (0.62,0.54,1.0) ≈ #9E8AFF; amber (1.0,0.74,0.28) ≈ #FFBD47; green (0.36,0.88,0.62) ≈ #5CE09E; text white 93%, textDim 66%, textFaint 50%. Fonts: micro = SF Mono medium at given size (default 10); headline 15 semibold; body 13; display 30 semibold.
- Backdrop (`:36-47`): gradient + radial cyan 34% at top-left r 620, violet 36% at (0.85,0.35) r 560, pink rgb(1,0.35,0.62) 18% at bottom-left r 520.
- Glass (`:50-72`): radius 16 default; ultraThinMaterial + tint gradient 14%→3% × strength; border gradient white 42%→7%→16%, 0.8 pt; shadow black 30% r 20 y 10. glassField: radius 10, black 22% fill, white 16% border 0.75 (`:80-83`).
- StatusDot 6×6, pulse opacity 0.35↔1 easeInOut 1.1 s repeat (off with Reduce Motion) (`:87-104`).
- HUDPanel (`:107-141`): header height 40, padding h16: code chip (micro 9.5, accent, capsule accent 16%, padding h6 v2), title uppercase micro 10.5 tracking 1.4 text 85%; hairline gradient 0.75; content padding 16; glass radius 18, tint accent, strength 0.7.
- HUDButtonStyle (`:150-175`): micro 10.5 tracking 0.6, padding h12, height 28, capsule; normal fill tint 16% (30% pressed), border tint 50% 0.75; prominent gradient tint→tint 72%, glow tint 45% r10 y2, text rgb(0.02,0.05,0.12), border white 35%; pressed scale 0.97; disabled opacity 0.4.
- HUDGauge height 5, track white 12%, fill gradient + glow r4, min width 4 (`:178-195`). HUDTag micro 9 tracking 0.8, padding h5 v2, capsule fill 12% border 45% 0.5 (`:198-212`). HUDNote symbol 11 + text 12 textDim, default `circle.dotted` (`:215-227`). Durations "m:ss"/"h:mm:ss"; greeting Good morning 5–12, afternoon 12–17, evening 17–22, else "Working late" (`:229-250`).
- Layout (`Views/BriefingView.swift:6-69`): full-window overlay, forced dark; status strip, 0.75 hairline white 14%, scroll; content max width 1240, padding h24 v18, spacing 22; wide (≥720) = two columns spacing 14, right column width `min(380, max(300, w*0.38))`; narrow = one column. Esc closes (`:42-45`). Primary column: Today (01), Continue (02), Feed (if enabled); secondary: Focus, Reading Queue, Day, Notes (`:55-68`).
- Status strip (`:73-168`): height 44, padding h20, ultraThinMaterial; cyan dot + "WREN" micro 11 tracking 2 + "MORNING BRIEFING" micro 10 tracking 1.4 faint; right: current space dot 7×7 + name uppercase; focus indicator ("FOCUS mm:ss" ticking 1 s / "FOCUS ON" / "FOCUS OFF", pulsing dot); "TODAY 1 h 5 min · 20 min LEFT" or "· LIMIT REACHED" (amber) or "TIME TRACKING OFF"; "N TABS · N LIVE"; close `xmark` 11 semibold in 24×24 (tooltip "Close  Esc"). Collapses to compact via ViewThatFits.
- 01 Today (`:172-313`): "TODAY'S PRIORITIES" — empty note `flag` "No priorities yet. Add up to three things that matter today."; rows: `circle` 14 cyan button marks done, text 14 (≤2 lines), `xmark` 9 remove; "Add a priority" field (h30, glassField, `plus` 10) while <3 open, else "THREE OPEN · FINISH ONE TO ADD ANOTHER". "NEEDS ATTENTION": duplicates ("N duplicate tabs open" + REVIEW), limit approaching/reached, feed errors, denied calendar/reminders; amber 2×16 bar per item; empty `checkmark.circle` green "Nothing needs attention.". Buttons: "BEGIN FOCUS · 25 MIN" (prominent) + "50 MIN", or "END FOCUS" (amber).
- 02 Continue (violet, `:317-445`): accessory "SAVE SPACE AS SESSION"; Recent Spaces chips (top 5 by last activity; capsule h28 padding h10; current cyan 18% fill / 70% border, else white 7% / 18%; icon 12 + name 12 + count micro 10); Recent tabs (6, "OPEN" cyan tag + space + relative time); "Closed — from the Archive" (5, "ARCHIVED" violet tag, "OPEN ARCHIVE" button); "Saved sessions" (`square.stack.3d.up` violet, "N TABS · 2 H AGO", "RESTORE" (skips already open tabs), trash). BriefingRow: height 30, padding h8, leading 18×18, title 13, hover fill white 10% radius 8 (`:448-475`).
- Hero (`Views/BriefingHero.swift`): wide = clock + 3-column tile grid (min 150, spacing 10, grid 500–640 wide), HStack spacing 24 bottom-aligned; narrow = stacked with adaptive grid 150–260 (`:49-62`). Clock (`:73-95`): accent-gradient capsule 22×2 + greeting uppercase micro 11 tracking 3 cyan; time HH:mm 64 thin monospaced, gradient white→cyan 85%, cyan glow r18; seconds micro 20 cyan 85%; date "Weekday, Month d" 16 medium textDim. Tiles: Open tabs (cyan, "N loaded · N Spaces"), To read (violet), Priorities (green, done/total with gauge, "—"/"none set"), Browsing today (cyan/amber with gauge vs daily limit, "Off" when tracking off), Focus (pulsing dot, countdown + progress, "Off · start one below") (`:38-48,97-124`). Tile: padding 14, label micro 9.5 tracking 1.2 faint, value 30 light monospaced (min scale 0.7), gauge or 3-pt spacer, detail micro 10 dim; glass radius 16 strength 0.9 (`:128-155`). Summary sentence line 13 dim + "COUNTED ON THIS MAC FROM YOUR OWN DATA · NO AI MODEL" micro 9 (`:63-68`).
- 03 Focus panel (`Views/BriefingModules.swift:6-91`): accessory status dot + "ACTIVE"/"IDLE"; metrics (name micro 10 tracking 1 faint, value micro 12 monospaced): Priorities "N of M done" + green gauge; Session "mm:ss left"/"No end time" + gauge + END FOCUS, or "Not running" + 25 MIN (prominent) / 50 MIN / OPEN-ENDED; Browsing today "X of Y" + gauge (amber when over) or "NO DAILY LIMIT SET"; "FOCUS SETTINGS" opens Settings.
- 04 Reading Queue (`:93-166`): accessory "N UNREAD"; "SAVE CURRENT PAGE"; field `link` "Paste a URL and press Return"; "Search the queue" (`magnifyingglass`) when not empty; empty `book` "Nothing saved. Pages you save on purpose appear here; Wren never adds tabs by itself."; up to 12 rows: `circle` cyan / `checkmark.circle.fill` green toggles read (strikethrough, faint), title 13, "SOURCE · SAVED MMM D" micro 9.5, click opens, `xmark` 9 removes. Field style: icon 10 faint, text 12.5, padding h10, height 30, glassField.
- 05 Your Day (violet, `:169-237`): accessory "UPDATED h:mm"; footer "ONLY SOURCES YOU TURN ON ARE READ. THEY STAY ON THIS MAC."; per source states: off `power` "Off. Turn on to show today's events/reminders from this Mac."; needs permission `lock` amber + "ALLOW ACCESS"; denied `lock.slash` amber "Access is off. Allow Wren in System Settings › Privacy & Security."; `hourglass` "Loading…"; error `exclamationmark.triangle`; empty `checkmark.circle` "No events today." / "No reminders due today.".
- 06 Notes (violet, `:239-271`): accessory "NOTE THIS PAGE"; up to 4 notes for pages currently open (text 13 ≤3 lines, page title micro 9.5), click opens; empty `note.text` "No notes on the pages you have open."
- 07 Intelligence Feed (`:273-387`): refresh button (tooltip: refetches; on open only if data >30 min old); empty `dot.radiowaves.left.and.right` "No feeds yet…", `tray` "No articles yet…", `hourglass` "Loading articles…"; article row: title 13 ≤2 lines, "SOURCE · 2 H AGO" micro 9.5, `bookmark` 11 cyan (Save to Reading Queue), `arrow.up.right.square` menu "Open in New Tab" / "Open in Current Tab"; manage area: `plus` field "Feed address (RSS or Atom), then Return", amber error, list name 12.5 + URL micro 9.5 + `minus.circle` amber remove; hairline 0.5 HUD.line.

## 5.6 Notes, Reading Queue, Quick Capture, Sessions, Tab tools (`State/BrowserState+Workspace.swift`)
- Toast `showNotice` visible 2.4 s, newer replaces older (`:61-69`).
- Briefing open hides command bar, takes keyboard focus from the page, animates `DS.Motion.surface`, refreshes due feeds and agenda (no timers) (`:73-101`); closing returns focus to the web view (`:82-91`); auto-show first launch of the day if enabled (`:104-112`).
- Private tabs can't be saved: "Private tabs can't be saved to notes or the reading queue" (`:132`). Reading queue toasts: "Saved to Reading Queue" / "Already in your Reading Queue" / "Only web pages can be saved to the Reading Queue" / "There is no page to save" (`:135-154`).
- Quick Capture (`:157-178`): kinds note/task/priority/link; link with empty text captures the current page and also adds it to the Reading Queue; toast "Captured <kind>" / "Nothing to capture". Capture page → "Captured page" (`:180-191`). Opening saved pages reuses an already-open tab in the Space (`:194-201`).
- Notes: "Notes attach to web pages" (`:205-216`); edit/save; empty deletes (`:218-227`).
- Sessions: save pinned+Today tabs of current Space; toasts "Saved session “X”", "No web pages to save in this Space", "Give the session a name" (`:233-245`); restore opens tabs unselected in original Space, skips already open, "Restored N tabs, skipped M already open" (`:250-268`).
- Duplicates (`:272-298`; `Support/TabTools.swift:46-49`): per profile; keep selected, else pinned, else most recent; pinned and split partner never closed. NSAlert "Close N duplicate tabs?" listing up to 4 titles, "Close Duplicates"/"Cancel"; closed tabs go to Archive (reason tidied); toast "Closed duplicate tabs" / "No duplicate tabs". Tab search = command bar scoped to tabs (`:300`).
- Developer actions (`:304-400`): only with Developer Mode; inspect (fallback toast "Right-click the page and choose Inspect Element"), reload, hard reload (`reloadFromOrigin`), view source panel, copy URL ("Copied page URL"), copy title+URL, open in new tab, open in split, clear site data (NSAlert "Clear data for host?" warning style, profile-scoped, reloads after; toasts "Cleared data for host"/"No stored data for host"), diagnostics panel, viewport sizes (animated standard). Page source errors "There is no loaded page. Open one, then view its source." / "WebKit could not provide this page's source." (`:406-411`).

## 5.7 Summarise This Page (⌥⌘S) — the AI feature
- Panel (`Views/SummaryPanel.swift`): floats top-trailing over the page, width `min(300+40, contentWidth − 64)`, `floatingSurface`, inset 12 top/right, slides in from trailing + fade (`Views/MainContentView.swift:14,50-60`). Header h40, padding h12: `list.bullet.rectangle` (inline size, medium, secondary) + "Summary" rowEmphasized + close `xmark` 10 semibold in 24×24 (tooltip "Close  ⌥⌘S") (`:38-62`); hairline 0.5; scroll max height 420, padding 12, spacing 12; page title secondary ≤2 lines (`:10-27`).
- States (`:65-129`): idle "Summarise a page with ⌥⌘S."; loading small spinner + "Summarising on this Mac…" / "Summarising on <host>…" / "Asking Anthropic…" + small "Cancel" (`:132-140`); done: model chip (capsule h22, padding h8, fill; `laptopcomputer` or `cloud`; e.g. "Llama 3.2 · on this Mac") (`:164-180`), three "•" bullets (body, selectable), caveat "Summaries can miss things. Check the page for anything important." (tertiary); failed: title + message + "Summary Settings…" (when relevant) + "Try Again". Done footer h40: "Copy", "Save as Note", spacer, `arrow.clockwise` Regenerate, small controls (`:142-160`).
- Errors (`Support/PageSummary.swift` SummaryError ~`:46-95`): "Ollama isn't running", "The model took too long" (2 min), "No model installed", "No text on this page", "No API key saved", "The API key was refused", "No summary came back", "Couldn't summarise this page", each with a help message.
- Behaviour (`State/BrowserState+Summary.swift`): ⌥⌘S toggles (`:8-14`); closing cancels (`:17-20`, animated standard); switching tabs clears it (`:24-27`); reads page once via JS in Wren's own content world — title + `document.body.innerText` collapsed, max 12,000 chars (`:42-68`; `Support/PageSummary.swift:11,35-38`); only http/https/file pages; Copy → "Copied summary"; Save as Note → note text "Summary\n• …" ("Saved summary as a note") (`:76-99`). Private tabs never cached.
- Prompt: exactly three bullets ≤25 words each (`Support/PageSummary.swift:114-131`); parsed to ≤3 points, ≤240 chars (`:145-146`). Providers: Ollama default `http://127.0.0.1:11434`, model auto = first "llama*" model, 5 s probe / 120 s generate timeouts (`:262-318`); Anthropic `https://api.anthropic.com/v1/messages`, default model claude-haiku-5-5, max_tokens 4000, 60 s timeout, key test via `/v1/models?limit=1` 15 s (`:366-425`); key in Keychain service `local.wren.summaries` / account `anthropic-api-key` (`:453-454`). Settings keys summaryProvider (default local), summaryCloudEnabled (false), summaryOllamaURL, summaryOllamaModel, summaryAnthropicModel (`:485-532`); route: cloud only if provider = anthropic AND cloud on AND key saved (`:534-537`). In-memory cache 50 entries keyed by URL + SHA-256 of text + provider + model (`:560-575,618`).

## 5.8 Copy Citation (⌥⌘C) and Copy Citation As (`State/BrowserState+Citation.swift`, `Support/Citation.swift`)
- Styles MLA 9 (default), APA 7, Harvard; last used remembered in key `citationStyle` (`Support/Citation.swift:7-26`; `State/BrowserState+Citation.swift:7`). Only http/https: else toast "There's no web page to cite" (`:12-16`). Sleeping tab cited from what the tab knows, without waking (`:19-24`). Metadata read once by JS: meta tags + JSON-LD Article/NewsArticle/BlogPosting authors and datePublished (`Support/Citation.swift:307-330`). Tracking params stripped from URL (`:236-254`). Copies plain text + RTF + HTML (italics kept) (`:409-421`). English month names; MLA abbreviations "Jan." … "Sept." (`:425-428`); MLA adds "Accessed <date>." when no publish date (`:430+`).
- Toast: "Copied MLA 9 citation." + " No author or date found, so check it." / " No author found…" / " No date found…" (`State/BrowserState+Citation.swift:44-52`).

## 5.9 Window sheets & sidebar hold
- Window-level sheets: iconPicker, note, sessionName, rename, space; icon picker and rename appear as sheets only when the sidebar is not docked (inline otherwise); one at a time, a half-filled sheet is never replaced (`State/BrowserState+WindowSheets.swift:5-40`).
- `holdsSidebarOpen(key, while:)` keeps the hover sidebar open while a sheet/popover/alert it owns is up; released on disappear (`Views/SidebarHold.swift:6-23`; `State/BrowserState+SidebarHold.swift:7-15`).

## 5.10 Proxy
- Toolbar/command bar toggle: "Add a proxy address in Settings › Proxy first" / "Proxy on: <summary>" / "Proxy off" (`State/BrowserState+Proxy.swift:16-25`). Applied to every profile's data store and the private store via `proxyConfigurations`; open pages keep connections until reloaded (`:29-33`).
- Proxy model (`Support/ProxySettings.swift`): kinds SOCKS5 / HTTP CONNECT (`:10,75-76`); keys proxyEnabled, proxyKind, proxyHost, proxyPort, proxyUsername; password in Keychain service "Wren Proxy" account "proxy" (`:15-21,55-64`); summary "<Kind> host:port" (`:35`); Test = TCP connect with 5 s timeout (`:88`).

## 5.11 Developer panel (Developer Mode on; default on, `Support/DayAgenda.swift:36`)
- Docked under the page, slides up from bottom + fade (`Views/MainContentView.swift:66-69`); forced dark, background HUD backdrop + ultraThinMaterial (`Views/DeveloperPanel.swift:59-60`); top hairline lineStrong 0.5; tab bar h34 padding h10 with tabs Navigation `arrow.triangle.turn.up.right.diamond`, Console `terminal`, Source `chevron.left.forwardslash.chevron.right`, Viewport `rectangle.dashed` (`Support/DeveloperTools.swift:7-18`) as micro 10 tracking 0.8 labels padding h10 h28 with 1-pt cyan underline when selected (`Views/DeveloperPanel.swift:19-25`); "WEB INSPECTOR" button, close `xmark` 10 in 24×24 (`:34-41`); content height 220 (`:57`).
- Navigation log (`:69-130`): caption "NAVIGATION DIAGNOSTICS — WEBKIT NAVIGATION CALLBACKS ONLY, NOT A NETWORK INSPECTOR", "This tab only" checkbox, CLEAR; rows time + kind (width 62; failed/terminated amber, finished green, redirect violet) + detail; keeps last 300 events (`Support/DeveloperTools.swift:106,153`).
- Console (`:138-230`): "RUNS ONLY WHEN YOU PRESS RUN · IN THE PAGE'S OWN CONTEXT · OUTPUT IS NOT SAVED", "OPEN INSPECTOR CONSOLE", CLEAR, output micro 11, input micro 12 + RUN.
- Source (`:234-300`): "THE PAGE'S MAIN RESOURCE AS LOADED (FROM WEBKIT'S WEB ARCHIVE)", COPY ("Copied page source"), RELOAD SOURCE; truncates display at 400,000 chars; text white 0.9 on dark.
- Viewport (`:304-390`): presets Small phone 375×667, Phone 393×852, Large phone 430×932, Tablet 744×1133, Tablet landscape 1024×768, Laptop 1280×800, Desktop 1920×1080 (`Support/DeveloperTools.swift:66-72`); tiles h40; custom W×H fields width 70 (limits 200–4000, `:75`) + APPLY; "RESET TO NORMAL"; disclaimer: not device emulation. Page shown centred in a frame with cyan 60% 0.75 border radius 9 and a size label "W × H (fit to window; requested …)" micro 10 cyan on dark 85% (`Views/DeveloperPanel.swift:368-390`).

## 5.12 Site permissions
- Kinds (`Support/SitePermissions.swift:8-46`): Camera `camera`, Microphone `mic`, Location `location`, Notifications `bell`, Screen sharing `rectangle.on.rectangle` (never saved as Allow, `:24`), Clipboard `doc.on.clipboard`. Decisions allow/deny per profile → origin → permission in `sitepermissions.json` (`:72-81`); unsaved "Allow" lasts the session (`:94-105`); "Reset This Site" (`:126-130`); deleted profile forgets its decisions (`:133-136`).
- Prompt (`Web/PermissionBridge.swift`): sheet NSAlert on the window: "“host” wants to <use your camera / …>", Allow / Don’t Allow, checkbox "Remember my choice for this site" (on by default), informative "You can change this anytime from the site controls in the sidebar." (`:185-205`). If macOS denies: "<Kind> is turned off for Wren in macOS" with "Open System Settings" / "Cancel" (`:210-229`). Navigation/tab close cancels pending prompts (`:123-131`). Notification and geolocation are shimmed in the page; camera/mic use WebKit's delegate (`:225-230`).
- Popover (`Views/SitePermissionsView.swift`): width 330, padding 14, spacing 10; "Permissions for" secondary + host headline; one row per permission: Label + menu picker Ask / Allow / Block (`:61-78`); state text "Allowed on this site" / "Blocked on this site" / "Not yet requested…" variants (`:100-110`); macOS denied/restricted warning with orange `exclamationmark.triangle.fill` and "Open Settings" link (`:83-95`); "Reset This Site"; footer about System Settings (`:26`). Non-web page: "Permissions are available on websites (http and https pages)."

## 5.13 Save-password prompt (`Views/PasswordPromptView.swift`)
- Card top-right over the page, width 280, padding 12 (outer 12), `floatingSurface(radius 12, shadow 16)`, drops in from top + fade; dismiss animates quick (`:72-83`). `key.fill` 15 accent in 22×22; "Save password?" / "Update saved password?" rowEmphasized + host secondary (`:12-26`); field group (fill, radius 6): Username plain field h26 (disabled for update), hairline, masked dots (max 16) h26 (`:28-45`); "Not Now" menu button with "Never for This Website" (`:48-58`); prominent small "Save"/"Update" (`:60-65`); footnote 10.5 tertiary "Saved to your login Keychain. Wren offers it when you next sign in." (`:67-70`). Survives the post-sign-in navigation (`:3-4`).

## 5.14 Password manager (`Web/PasswordManager.swift`)
- Keys passwordsEnabled (default on), passwordsNeverSave (`:24-25`); script in isolated content world "WrenPasswords", handler `wrenPasswords` (`:26-27`); never installed in private tabs and refuses messages from them (`:86`). Only http/https frames; https and http accounts are separate (`:87-90`).
- Saving: captured on submit, submit-button click, Enter (`script :35-63`); password = `new-password` field, else 2nd of 3 (change form) or the first (`:46`); username from the form or an identifier typed on an earlier step within 10 min (two-step sign-in) (`:113-120`); no prompt if unchanged or host is "never" (`:115,121-122`); prompt is Save vs Update (`:123-124`). Stored as internet password in the login Keychain (`:61-66`).
- Autofill (`script :69-184`): on focus of a username/password field, a dropdown under the field: fixed position, z-index max, min width `max(220, min(fieldWidth, 360))`, max 360, padding 4, radius 10, 13 px system font; light bg rgba(252,252,252,0.97) text #1f1f1f, dark rgba(44,44,46,0.97) text #eeeeee; title 11 px 600 #8a8a8e; rows padding 6 8, radius 7, hover rgba(124,92,255,0.14) (dark 0.3); key glyph #7C5CFF 12 px; Esc hides; hides on blur; fills username + password on click. Not for `new-password` / one-time-code fields.
- Dropdown: left max(4, field.left), top field.bottom+4; shadow 0 8 28 rgba(0,0,0,0.18) + 0.5px ring rgba(0,0,0,0.12) (dark 0.5 / white 0.12); header "Wren Passwords"; each row 🔑 + account or "(no username)"; closed shadow DOM; only trusted clicks (`Web/PasswordManager.swift:255-297`).

## 5.15 Content blocker (`Web/ContentBlocker.swift`)
- Native WKContentRuleList "wren-basic-blocklist-v1", key contentBlockerEnabled (default on) (`:7-15`). 77 ad/tracker domains (doubleclick.net … app-measurement.com) blocked as **third-party** loads with regex `^[a-z]+://([^/:]+\.)?<domain>[:/]` (`:18-44`); plus CSS hide `ins.adsbygoogle, .adsbygoogle, [id^='google_ads_iframe'], [id^='div-gpt-ad'], .ad-slot, .advertisement` (`:45-51`). Status strings "N tracker/ad domains blocked" / "Content blocking unavailable" / "Rule list failed to compile: …" (`:60-73`).

## 5.16 Downloads (`Web/DownloadManager.swift`)
- Saved straight into ~/Downloads, no prompt (`:46,127-138`); "/" and ":" replaced with "-", empty → "download" (`:158-161`); name clash → "name 2.ext", "name 3.ext"… (`:163-176`). Library button shows a progress ring (average fraction of active downloads) and drop-in/check animations on start/finish (`:50-58`). Private-tab downloads leave the list when the last private tab closes; files stay (`:95-108`). Cancel / Clear (`:85-93`).

## 5.17 Web view behaviour (`Web/WebViewRepresentable.swift`)
- Web view owned by the tab, re-parented into the visible container (survives view updates; destroyed by the sleeper) (`:5-27`).
- Page context menu (`:64-120`): WebKit's "Open Link in New Window" retitled "Open Link in New Tab"; adds "Open Link in Peek" and "Open Link in Private Tab"; "Developer" submenu in Developer Mode.
- Link clicks (`:232-257`): schemes outside http/https/about/data/blob/file/javascript go to the OS (mailto:, tel:…) (`:164,237-241`); ⌘-click → new background tab, ⌘⇧-click → new selected tab (`:244-248`); ⇧-click → Peek; pinned tab + link to another site (main frame) → Peek when "peekLinksFromPinnedTabs" (default on) (`:249-255`; `State/BrowserState.swift:2096-2101`).
- Downloads when WebKit can't show the MIME type or `Content-Disposition: attachment` on main frame (`:259-268`).
- window.open/target=_blank (`:383-405`): sized popups (width+height given — usually "Sign in with…") and pinned-tab cross-site links open in a Peek keeping window.opener; else adopted as a popup tab. "Open Link in Private Tab" loads in a fresh private tab instead. `window.close()` closes the tab — pinned tabs only unload (`:407-415`).
- Google Docs/Sheets/Slides/Drawings/Forms: pinch magnification disabled and reset to 100% (`:300-314`). On finish: history recorded for http/https, pending scroll position restored (`:316-330`).
- JS alert/confirm/prompt: sheet NSAlert titled "<host> says" / "This page says" with OK (/ Cancel) (`:445-506`); file upload uses an open panel (`:478`).
- Error page HTML (`:511-535`): centered, 15 px system font, secondary #5f5f66 (dark #a3a3ab), accent #5b3fd6 (dark #a99bff), h1 22 px 600 "Wren can’t open this page", message, URL in 12 px code, "Try again" link; max-width 480, height 85vh. Cancelled (102/204) errors ignored (`:361`).

## 5.18 Extensions engine (`Web/ExtensionManager.swift`)
- WKWebExtensionController (macOS 15.4+); list in `extensions.json`, files copied to `<data>/Extensions/<id>` (`:58,80`). Add panel "Add Extension" / prompt "Add": unpacked folder with manifest.json, .zip, .crx (Cr24 header stripped), or an app with a Safari web extension appex (`:110-122,309-345`). Errors (`:44-48`). Install confirmation NSAlert "Add “Name”?" listing "• Read and change all your data on all websites" or up to 6 match patterns "and N more", "• Permissions: …", "Only add extensions you trust.", "Add Extension"/"Cancel" (`:160-180`).
- Runtime permission requests: "“X” wants more permissions", "…wants access to more websites", "Allow “X” to read and change this site?" with Allow / Don’t Allow (`:501-540`). Action popups: transient NSPopover under the toolbar button (or top of content when the button is hidden), holds the hover sidebar open (`:453-492`). Extensions never see private tabs (`:564-566`). Tab open/close/activate/change events forwarded (`:246-276`).

## 5.19 Importers (logic)
- Arc (`Import/ArcImporter.swift`): reads only the folder granted via NSOpenPanel (`:13-14,44`); sidebar `StorableSidebar.json` parsed by `Import/ArcSidebarParser.swift`; Spaces matched by name case-insensitively → merged, else created with Arc's color (fallback palette by index) and icon, spaces from one Arc profile share one Wren profile (`:154-178`); pinned tabs (with folder) and unpinned tabs added if URL not already in the Space (`:180-188`); distinct icons enforced (`:190`); favorites: one list per Arc profile → first imported space of that profile (`:191-201`); untouched default "Personal" Space removed when replaced (`:203-208`). Report lines: "Spaces: N created, M merged into existing spaces", "Pinned tabs: N (in M folders)", "Open (unpinned) tabs: N", "Favorites: N, added to …", "Bookmarks: N added (M duplicates skipped)", "History: N entries added" (`:123,148,218-225`). Sensitive: Arc Safe Storage key → passwords to Keychain, cookies into matching profile stores ("open tabs may need a reload") (`:237-316`). CSV: RFC 4180 parser, columns by header, "You can now delete the CSV file: …" (`:322-351,357-435`). Not importable (`:18-22`): Extensions, Boosts, Easels and Notes, split layouts ("re-open split view with ⌃⇧="), Little Arc/Air Traffic Control/Library media/Arc Max.
- Dia (`Import/DiaImporter.swift`): per-profile bookmarks + history into the current Space's profile; not importable: Spaces/open tabs (binary session files), extensions, Dia assistant/Skills/chat history (`:16-18`). Chromium bookmarks/history/password/cookie decryption shared in `Import/ChromiumProfileData.swift`, `Import/ChromiumDecryptor.swift`, `Import/SQLiteDatabase.swift` (history DB copied first so the browser can stay open).
- ArcX (`Import/ArcXImporter.swift`): reads ArcX's session/bookmarks/history JSON, merges same-name Spaces, skips duplicates; passwords from Keychain; cookies from ArcX's WebKit folder (binary cookies via `Import/BinaryCookies.swift`); not importable: notes, reading queue, Screen Time/Focus, Archive; tabs lose back/forward history and scroll (`:16-18`).

## 5.20 Small behaviours
- Search engines Google (default), DuckDuckGo, Bing, Ecosia; key `searchEngine`; `&+=?#` percent-encoded in queries (`Support/SearchEngine.swift:3-30`).
- Favorite matching ignores scheme, `www.`, host case, default ports, trailing slash, fragment, query order; a favorite without a query also matches the page with one (`Support/FavoriteMatch.swift:1-11`).
- Esc in full screen: first Esc leaves the page's own full screen; a second Esc within 2.0 s leaves window full screen; a lone Esc goes to the page (`Support/FullScreenEscape.swift:1-30`).
- Per-site zoom keyed by host without `www.`, key `siteZoomLevels`, 100% not stored (`Support/SiteZoom.swift:1-40`).
- Screen sharing (`Web/ScreenShare.swift`): macOS content-sharing picker each time; frames max 1280 px wide, 10 fps, JPEG pushed to the page shim (`:40-50,108,135-150`).
- Default browser request (`Support/DefaultBrowser.swift:6-13`). App memory footprint shown in Memory debug view (`Support/AppMemory.swift`).
- Memory window (`Views/MemoryDebugView.swift`, opened from `App/WrenApp.swift:34`): min 640×360; per-tab rows; "Refresh", "Run Sleep Check Now", "Sleep All Background Tabs"; "Last check <time> · N slept"; note that each awake tab has its own WebContent process (`:54-81,121-130`).

## 5.21 Windows (scenes) (`App/WrenApp.swift`)
- "Wren" main (single window, id main) min 760×480, default 1280×820 (`:10-20`); "History & Bookmarks" 680×560 (`:27-31`); "Tab Memory" 760×480 (`:33-37`); "Import from Arc" 600×720, "Import from Dia" 600×720, "Import from ArcX" 600×620 (`:39-55`); Settings window (`:57-58`).
- Quit flushes session/screen time/workspace synchronously; closing the last window does not quit (`App/WrenApp.swift:60-76`).

# 6. Prioritized gap list against `ArcXWin/`

**Scope of the comparison.** `ArcXWin/` (WinUI 3 + WebView2, C#) exists only on branch `origin/m14/wonderful-einstein-i60grp`, not on this branch. Citations in this section that start with a file name and no `Wren/`-style folder (`MainWindow.xaml`, `Views/CommandPalette.cs`, `Services/…`) are relative to `ArcXWin/` on that branch. Mac behaviour is cited in the sections named in brackets, e.g. [§2.3].

**Status codes.**
- **Ported**: same behaviour and visibly the same.
- **Partial**: the feature exists but looks or behaves differently in ways a user would notice.
- **Missing**: no equivalent in `ArcXWin/`.

**How priority was set.**
- **P1** covers the screens a user sees in the first minute: the window, sidebar, command bar, start page and Peek, plus tab semantics that change what happens to a user's tabs.
- **P2** covers secondary screens and interactions.
- **P3** covers whole Mac modules that `ArcXWin/README.md:25-29` lists as "Not ported yet", or that are absent without being listed there.

Within each screen, items are listed in the order a Windows developer should fix them.

## 6.0 Summary table

| # | Screen / feature | Status | Priority |
|---|---|---|---|
| 1 | Window frame, backdrop, size | Partial | P1 |
| 2 | Sidebar toolbar row | Partial | P1 |
| 3 | Address pill | Partial | P1 |
| 4 | Favorites grid | Partial (semantics differ) | P1 |
| 5 | Space header row | Partial | P1 |
| 6 | Pinned section, folders, divider | Partial | P1 |
| 7 | Today section, Tidy / Clear | Partial (Tidy semantics differ) | P1 |
| 8 | Tab rows | Partial | P1 |
| 9 | Space bar | Partial | P1 |
| 10 | Space tint (wash) | Partial | P1 |
| 11 | Auto-hide sidebar | Partial | P1 |
| 12 | Content panel | Partial | P1 |
| 13 | Command bar | Partial | P1 |
| 14 | Start page | Partial | P1 |
| 15 | Peek | Partial | P1 |
| 16 | Tab lifecycle: close, reopen, archive, sleep, save | Partial | P1 |
| 17 | Private tabs and private start page | Missing | P1 |
| 18 | Modifier-click (background tab, Peek, split) | Missing | P1 |
| 19 | Settings window | Partial (small subset) | P1 |
| 20 | Keyboard shortcuts and menu bar | Partial | P1 |
| 21 | Context menus | Partial | P2 |
| 22 | Drag and drop | Partial | P2 |
| 23 | Split view | Partial | P2 |
| 24 | Space editor | Partial | P2 |
| 25 | Library popover (downloads + archive) | Missing as a popover | P2 |
| 26 | Downloads UI | Missing | P2 |
| 27 | Find bar | Missing | P2 |
| 28 | Zoom badge and Zoom HUD | Missing | P2 |
| 29 | Picture in Picture | Missing | P2 |
| 30 | Print / Save Page As | Partial (Export PDF only) | P2 |
| 31 | Passwords: save card, autofill, manager | Partial | P2 |
| 32 | Site permissions | Missing | P2 |
| 33 | Content blocker | Ported (domain list) / Partial (UI) | P2 |
| 34 | Tab icon picker, custom favorite icons | Missing | P2 |
| 35 | History and Bookmarks window | Missing | P2 |
| 36 | Import (Arc / Dia / ArcX / Chromium / CSV) | Partial | P2 |
| 37 | Load indicators | Partial | P2 |
| 38 | Space switching animations and swipe | Missing | P2 |
| 39 | Morning Briefing | Missing | P3 |
| 40 | Screen Time, Focus, usage limits, interruption screen, status pills | Missing | P3 |
| 41 | Summarise This Page (AI) | Missing | P3 |
| 42 | Copy Citation | Missing | P3 |
| 43 | Notes, Reading Queue, Quick Capture, Sessions | Missing | P3 |
| 44 | Developer panel and viewport presets | Missing | P3 |
| 45 | Tab Memory window | Missing | P3 |
| 46 | Web extensions | Missing | P3 |
| 47 | Updates (GitHub releases, signed install) | Missing | P3 |
| 48 | Welcome Tour | Missing | P3 |
| 49 | Proxy | Missing | P3 |

## 6.1 P1 — Window and sidebar chrome

### 1. Window frame — Partial
- **Size.** Windows opens at 1360 × 860 (`MainWindow.xaml.cs:38`). Mac opens at 1280 × 820, minimum 760 × 480 [§2.2]. Windows sets no minimum size.
- **Backdrop.** Windows uses Mica (`MainWindow.xaml.cs:40`). That matches the Mac's translucent sidebar in spirit. The Mac draws its own colour wash on top of it [§2.1, §2.2]; see item 10.
- **Title.** Windows uses "{tab title} - ArcX" (`MainWindow.xaml.cs:205`, `:305`). Mac has a hidden title bar and the product name Wren [§2.2]. Rename to Wren.
- **Title strip.** Windows reserves a 32-px title strip above the content (`MainWindow.xaml`). Mac has no strip; the content panel starts 8 pt below the window top [§2.2].
- **To match.** Default 1280 × 820, minimum 760 × 480, no visible title text, product name "Wren".

### 2. Sidebar toolbar row — Partial
- **Width.** The Windows sidebar is a fixed 264 px (`MainWindow.xaml:63`). The Mac sidebar is user-resizable within its min/max, and its width is persisted [§2.2, §4.7].
- **Buttons.** Windows has: hide-sidebar, Back, Forward, Reload (Segoe Fluent glyphs, `MainWindow.xaml`; style `ToolbarButton` 28 × 28, glyph 13, radius 6, `Styles/Theme.xaml`).
- **Missing buttons.** Stop (the Reload button turns into `xmark` while loading), the Extensions button and the site-controls menu are all missing [§2.3].
- **Hover.** The Mac hover plate animates in 0.12 s [§2.3]. Windows has no hover timing; it uses the default instant state change.
- **To match.** Add Stop and the Extensions button, and make the sidebar width draggable and persisted.

### 3. Address pill — Partial
- **Ported.** Height 34, margins 10,0,10,10, radius 10, placeholder "Search or enter website", text 13 medium (`MainWindow.xaml:92-94`, `Styles/Theme.xaml` PillButton). These match Mac [§2.3].
- **Different.**
  - The Windows empty state has no leading `magnifyingglass` 12-pt glyph, and the placeholder is not in the `placeholder` colour at 12 pt [§2.3].
  - Windows shows a star (bookmark) button 26 × 26 inside the pill. Mac shows, in order: Private badge, Zoom badge, Copy link `link`, Site controls `slider.horizontal.3` [§2.3].
  - Windows shows loading as a 2-px indeterminate ProgressBar at the pill's bottom. Mac fills the pill from inside with the space colour at 18 %, proportional to real progress, animated 0.22 s [§2.6].
  - Mac shows the host without `www.`, middle-truncated [§2.3]. Windows uses CharacterEllipsis (end truncation) (`MainWindow.xaml:94`).
- **To match.** Swap the star for Copy link and Site controls. Add the Private and Zoom badges. Replace the ProgressBar with a determinate inner fill. Use middle truncation of the bare host.

### 4. Favorites grid — Partial; the semantics differ
- **Semantics (most important).**
  - On Windows, favorites are live `TabItem`s held in `Space.Favorites` (`Models/Workspace.cs:36`, `:40`). Closing one unloads it and resets it to its pinned URL (`MainWindow.xaml.cs:407`).
  - On Mac, favorites are bookmarks, not tabs. Clicking one opens or focuses a normal tab. A tile is "active" only while the selected tab's URL matches it. Favorites never appear in the archive [§1.3, §3.4].
- **Layout.**
  - Same: 2 columns, tile 115 × 44, favicon 20 (`MainWindow.xaml`, `Styles/Theme.xaml` SidebarGridItem).
  - Different gap: Windows uses margin 0,0,6,6 (6-px gap). Mac uses 8.
  - Windows has no odd-last-tile-spans-row rule and no height cap with scrolling [§2.3].
- **Missing.**
  - Unread dot (7 × 7 `notification` red) driven by "(N)" titles [§2.3, §3.4].
  - Selection ring (1-pt `selectionRing` stroke) on the active tile.
  - Dashed drop outline and the "Drop here to add to Favorites" empty zone [§2.3].
  - "Open in New Tab" and "Share…" in the tile menu. Windows has Rename…, Remove from Favorites, Copy Link (`MainWindow.xaml`). Mac has no Rename [§3.3].
- **To match.** Make favorites bookmark records. Use a gap of 8. Add the span rule, the unread dot, the ring and the drop affordances.

### 5. Space header row — Partial
- **Windows.** Space icon + name 13 semibold + "…" menu (`MainWindow.xaml`).
- **Mac.** Height 30, h-padding 10. On the left, `chevron.down` 9 pt `textTertiary` + name 13 semibold; this opens a menu of all spaces with a checkmark on the current one. On the right, `ellipsis` 12 pt in 24 × 24 for space options [§2.3]. Mac shows no space icon in this row.
- **To match.** Drop the icon, add the chevron, and make the name a space-switch menu.

### 6. Pinned section, folders, divider — Partial
- **Ported.**
  - Pinned list, divider slot 16 high with a 1-px line (Mac: 20-pt slot) (`MainWindow.xaml`).
  - Folder rows with chevron and folder glyph.
  - Collapsible folders persisted (`Models/Workspace.cs:34`).
  - Drop on the divider to pin (`MainWindow.DragDrop.cs`).
- **Different.**
  - Windows indents folder children 18 (`Models/TabItem.cs`). Mac indents 12 [§2.3].
  - Windows folder rows show a count. Mac shows none; it shows `folder` / `folder.fill` 12 pt and a trailing `chevron.right` rotated 90° when open [§2.3].
  - The Mac divider turns 2 pt `accent @ 70 %` while it is a drop target [§2.3]. Windows has no target state.
  - The empty "Drag tabs here to keep them" hint, with a dashed [3,3] outline while dragging, is missing [§2.3].
- **To match.** Slot 20, indent 12, no count, a divider highlight, and the empty hint.

### 7. Today section, Tidy / Clear — Partial; Tidy semantics differ
- **Label.** Windows shows a "Today" 12-pt label with QuietTextButtons "Tidy" / "Clear" (`MainWindow.xaml`; height 24, font 11.5, `Styles/Theme.xaml`). Mac shows no "Today" label; the right-aligned `TidyClearRow` is height 24 and has three width fallbacks (labelled with icons `wand.and.stars` / `xmark.circle` → icon-only → `ellipsis` menu) [§2.3].
- **Tidy semantics.** Windows Tidy archives tabs idle ≥ 1 hour (`MainWindow.Spaces.cs:304-307`). Mac Tidy archives duplicate Today tabs (same URL without fragment) with reason `tidied`, then groups the rest by site, and shows 12-pt feedback text for 2.5 s [§4.2 Tidy, §2.3].
- **Clear.** Same on both: archives all Today tabs.
- **New Tab row.** Ported; `plus` 12 pt + "New Tab" 13, height 36.
- **Trailing area.** The 44-pt empty drop area under the list is missing [§2.3].
- **To match.** Replace the Tidy algorithm. Remove the "Today" label. Add icons and the width fallbacks.

### 8. Tab rows — Partial
- **Ported.** Height 36, favicon 16, title 13, radius 8, close button shown on hover (`MainWindow.xaml`, `Styles/Theme.xaml` SidebarRowButton / SidebarListItem).
- **Different.**
  - Windows rows have margin 0,1, which gives a 2-px gap between rows, the same as Mac spacing 2.
  - The selected Mac row has a `sidebarActive` fill **plus a shadow** (`shadow` colour, radius 1.5, y 0.5) and medium-weight `textPrimary` title. `StableWeightTitle` reserves the medium width so the text never shifts [§2.3]. Windows shows only a selection fill; the weight and shadow are missing.
  - Windows has no `PinnedResetButton` (`arrow.uturn.backward` in an 18 × 18 circle + "/"). That button shows on a pinned tab that left its pinned URL [§2.3].
  - Windows has no background-loading spinner (`LoadArc`: 12 × 12 arc, 0.9 s rotation) [§2.6].
  - Windows has no split-partner mark or audio indicator [§2.3].
- **To match.** Add the selected shadow and weight with stable width, the reset button, LoadArc and trailing marks.

### 9. Space bar — Partial
- **Ported.**
  - Library button, space buttons (ToolbarButton style), "+" (`MainWindow.Spaces.cs`).
  - Current space = `ArcSidebarActive` (`MainWindow.Spaces.cs:58`).
  - Drop on a space to move.
- **Different.**
  - The Mac selected plate **slides** between buttons (matched geometry, `space` 0.30 s). The Windows plate jumps [§2.3].
  - Mac drop-target fill is space colour at 22 % with scale 1.12 (0.22 s). Windows uses space colour at alpha 110 ≈ 43 % with no scale (`MainWindow.Spaces.cs:66`).
  - The overflow behaviour (horizontal scroll with 10-pt edge fades, auto-centring the current space) is missing [§2.3].
  - The Library button's download progress ring and drop-in arrow animation are missing [§2.3].
  - The Proxy button with a green dot is missing [§2.3].
- **To match.** Sliding plate, a 22 % target fill plus 1.12 scale, edge fades, and the download ring.

### 10. Space tint (wash) — Partial
- **Ported.** Saturation × 0.9, smoothstep with 9 stops, opacity 0.26 → 0.10 (light) / 0.38 → 0.16 (dark) (`Views/Ui.cs` SpaceWash) [§2.1].
- **Different.**
  - In dark mode, Windows darkens the colour inside the same gradient. Mac draws a **separate** black overlay 0 → 0.20 on top [§2.1]. Dark sidebars therefore look more saturated on Windows.
  - Mac crossfades the tint over 0.30 s when the space changes. Windows switches instantly.
- **To match.** A separate black overlay layer and a 0.30-s crossfade.

### 11. Auto-hide sidebar — Partial
- **Ported.** Hide/show (Ctrl+\\), an edge hover strip, and an overlay sidebar with margin 8, radius 12, border, `ArcFloating` fill and width 264 (`MainWindow.xaml:159`, `MainWindow.xaml.cs`).
- **Different.**
  - The Windows hot strip is 8 px (`MainWindow.xaml:159`). Mac's is 6 pt [§2.2].
  - Windows opens after a 450-ms timer (`MainWindow.xaml.cs:42`). Mac opens on hover immediately and closes 200 ms after the pointer leaves [§3.1].
  - Mac keeps the overlay open while a menu is tracking, the resize handle is dragged, the command bar or a sheet is open ("sidebar hold") [§3.1, §5.9]. Windows has none of these rules.
  - Mac's toggle button reads "Keep Sidebar Open" in overlay mode [§2.3]. Windows has no such label.
  - The Mac shortcut is ⌘S [§1.14]. Windows uses Ctrl+\\.
- **To match.** A 6-px zone, immediate open, 200-ms close and the hold rules.

### 12. Content panel — Partial
- **Ported.** Margin 0,0,8,8; radius 12 (`MainWindow.xaml:168`).
- **Different.**
  - Windows draws a 1-px `ArcHairline` border. Mac draws **no border** but a shadow (`shadow` colour, radius 3, y 1) [§2.4].
  - Windows shows the password prompt as an `InfoBar` across the top (`MainWindow.xaml:171`). Mac shows a floating card at the top right, 280 wide [§5.13].
  - Snapshot images while waking or sleeping (0.2-s fade) are missing [§2.4].
  - The notice toast (bottom centre, 0.16 s) is missing [§2.4].
- **To match.** Remove the border, add the shadow, and replace the InfoBar with the card.

## 6.2 P1 — Command bar (`Views/CommandPalette.cs`)

### 13. Command bar — Partial
| Property | Mac [§2.7] | Windows | Fix |
|---|---|---|---|
| Scrim | black 8 % | alpha 90/255 ≈ 35 % (`:43`) | 8 % |
| Card width | max 640, shrinks; inset 24 | 640 fixed (`:25`) | shrink with window |
| Top offset | 96 | 90 (`:25`) | 96 |
| Radius | 16 | 14 (`:25`) | 16 |
| Surface | opaque `floating`, 0.5-pt edge, shadow 24 / y 8 | Acrylic in-app fill, 1-px border, no shadow (`:34`) | opaque + shadow |
| Input height / font | 56 / 19 pt | 44 / 16 (`:23`) | 56 / 19 |
| Leading glyph | `magnifyingglass` / `rectangle.stack` / `square.stack` 16 pt | none | add |
| Clear button | `xmark.circle.fill` 14 pt | none | add |
| Row height | 32 | 38 (`:85`) | 32 |
| Row icon | 18 × 18 frame, glyph 13 / favicon 16 | Segoe glyph 14 (`:89`) | match |
| Trailing | shortcut hint or verb + `return` glyph on highlight | none | add |
| List max height | 400 | 420 (`:24`) | 400 |
| Section header | 11 pt uppercase, tracking 0.6 | 11 pt at 55 % opacity | uppercase + tracking |
| Sections | Go to, Search the Web, Open Tabs, Favorites, Spaces, Bookmarks, History, Actions, Quick Capture, Notes, Reading Queue, Captured | Suggestions, Tabs, Spaces, Bookmarks, History, Commands, Archive (`>archive`) | rename and add the missing ones |
| Scopes | all, tab search (⇧⌘A), space switcher (⇧⌘P), "+ " capture (⌥⌘N) | one scope | add |
| Animation | appears with `surface` 0.18 s | none | add |
| Empty scope text | "No matching tabs" / "No matching spaces" | none | add |
| Placeholders | four, by mode [§2.7] | one | add |

The hover-versus-keyboard highlight rule is also missing: the pointer only takes over after it moves [§3.6].

## 6.3 P1 — Start page (`Views/StartPage.cs`)

### 14. Start page — Partial
| Element | Mac [§2.8] | Windows | Fix |
|---|---|---|---|
| Greeting | 30 semibold | 34 semibold (`:16`) | 30 |
| Subtitle | "What are you looking for?" 15 `textSecondary` | same text, 15 at 65 % opacity | ported (colour token) |
| Search field | 46 high, max 520, radius 12, glyph 14, 0.5 hairline → 1 pt accent 45 % on focus (0.16 s), focused on appear | 46, max 520, radius 12, font 15, no glyph, default focus visuals (`:17`) | add glyph and focus ring |
| Chips | height 28, icon 12 in space colour, current = space colour 14 %, hover `itemHover`, only with > 1 space, edge fades | radius 14, padding 12,4, current = space colour alpha 50 ≈ 20 %, no icon | 14 %, add icon |
| Briefing button | `scope` capsule, height 28 | missing | add when Briefing exists |
| Destinations | pinned only, max 6, plate 52 radius 12, icon 22, title width 72, spacing 20 | pinned **+ favorites**, max 6 (`:78`), plate 52 (`:83`), icon 24, width 76, spacing 18 | pinned only, 22 / 72 / 20 |
| Recent | 4 entries, one per host, row 30, favicon 14, host on the right | 4 entries, row 32, favicon from `/favicon.ico` | row 30, one per host |
| Greeting hours | 05–11 / 12–16 / 17–21 / night | same | ported |

### 15. Peek — Partial (`MainWindow.Extras.cs`)
| Property | Mac [§2.5, §3.7] | Windows | Fix |
|---|---|---|---|
| Scrim | black 16 % | alpha 110 ≈ 43 % (`:115`) | 16 % |
| Inset | 40 left/right, 24 top/bottom | 56 all sides (`:108`) | 40 / 24 |
| Radius | 16, shadow 28 / y 9.33, `floatingEdge` | 14, 1-px border (`:108`) | 16 + shadow |
| Header | 40 high: close, back, favicon 14, title 13 medium over host 11.5, Copy Link, Open as Tab (⌘O) | padding 14,6,6,6; "Open as a tab" and "Close (Esc)" buttons | add back, favicon, two-line title, Copy Link |
| Loading | own LoadingBar | none | add |
| Animation | fade, `surface` 0.18 s | none | add |
| Triggers | cross-site nav from pinned tab; ⇧-click; sized pop-ups | cross-site nav from pinned tab **or favorite** (`NavigationStarting`); sized pop-ups go to WebView2's own window (`MainWindow.xaml.cs:237`) | match Mac triggers |

## 6.4 P1 — Tab semantics

### 16. Tab lifecycle — Partial
- **Auto-archive.** Windows checks every minute (`MainWindow.xaml.cs:73-74`, `:363-371`). The Mac checks at start-up and on every sleep sweep, which runs every 15–60 s but only while a window is visible (`State/TabSleepManager.swift:56-86`) [§4.2 Archive]. Timing therefore roughly matches; the difference is that Windows also archives while the window is hidden.
- **Archive reasons and limits.** Windows uses settings 0–720 h (`MainWindow.Dialogs.cs:15`). Mac offers fixed choices: 12 h, 24 h, 7 d, 30 d, never [§4.2].
- **Save debounce.** Windows saves after 4 s (`MainWindow.xaml.cs:77`). Mac saves after 1.0 s [§4.2 Saving].
- **Sleep.** 10 min on both; audio tabs are exempt on both. Mac also exempts the visible tab, split partners and downloading tabs, and keeps a snapshot [§4.4]. Windows: low memory + suspend, then the WebView is closed (`README.md`).
- **Reopen closed tab.** Both reopen into the tab's original space. Windows has no separate stack: it takes the newest archive entry with reason "closed" and opens a fresh tab at the end of Today (`MainWindow.xaml.cs:539-547`). Mac keeps a dedicated reopen stack of at most 50 [§4.2 Close].
- **Close selection.** Mac selects the tab now at the same index in Today [§4.2]. Windows: see `MainWindow.xaml.cs:393` onward; match the Mac rule.
- **Pinned tab close.** Both unload and reset to the pinned URL (`MainWindow.xaml.cs:407`) [§4.2]. Ported.

### 17. Private tabs — Missing
- Mac has private tabs (⇧⌘N), backed by a non-persistent data store [§4.2 Private tabs].
- Mac UI for them: a Private section in the sidebar (`privateWash` fill, radius 12), a "Private" badge in the pill, and a private start page [§2.3, §2.9].
- Windows has none of these. Map them to a WebView2 InPrivate profile.

### 18. Modifier-click — Missing
- Mac: ⌘-click opens a background tab, ⌘⇧-click opens a foreground tab, ⇧-click opens Peek [§5.17].
- Windows: links always follow WebView2 defaults, or `NewWindowRequested` turns them into a new foreground tab (`MainWindow.xaml.cs:237`).

## 6.5 P1 — Settings and shortcuts

### 19. Settings — Partial
- **Windows.** A single ContentDialog, 460 wide, max height 560 (`MainWindow.Dialogs.cs:42`, `:53`). It holds only: search engine, sleep minutes, archive hours, block ads, save passwords, reset ad exceptions, profiles list (`:13-17`).
- **Mac.** A Settings window with 12 tabs [§1.13]: General, Profiles, Privacy, Proxy, Import, Passwords, Screen Time, Focus, Briefing, Developer, Summaries, Extensions.
- **Missing on Windows.**
  - General: sidebar position and appearance options.
  - Privacy: site permissions and the clear-data controls.
  - Every module tab from the P3 list.
- **To match.** Turn Settings into a separate window with a left tab list mirroring §1.13, and fill in each tab as its module is ported.

### 20. Keyboard shortcuts and menus — Partial
- **Windows.**
  - Shortcuts come from `Assets/page.js` postMessage: Ctrl+T/K/L/W/D/+/\\, Ctrl+Tab, Ctrl+1..9, Alt+1..9 for spaces, Ctrl+Shift+T, Ctrl+Shift+= split.
  - Windows has no menu bar.
- **Mac.** The full table is in §1.14.
- **Missing on Windows.**
  - ⇧⌘A tab search and ⇧⌘P space switcher.
  - ⌥⌘N capture.
  - ⌘F, ⌘G and ⇧⌘G find.
  - ⌘0, ⌘+ and ⌘− zoom.
  - ⌘P print and ⌘Y history.
  - ⇧⌘B briefing, ⌥⌘S summary, ⌥⌘C citation.
  - ⌘O open Peek as a tab.
  - ⌘[ and ⌘] back/forward, ⇧⌘]/⇧⌘[ next/previous tab, ⌥⌘R back to pinned URL, ⇧⌘C copy link (Windows uses toolbar buttons and the context menu only).
  - ⌘. stop.
- **Mapping and fixes.**
  - Map ⌘ to Ctrl and ⌥ to Alt. Mac switches spaces with ⌃1–9 and ⌥⌘←/→ [§1.14]; ⌃1–9 collides with Ctrl+1–9 on Windows, so keep a distinct modifier (Alt+1–9 today, or Ctrl+Alt+1–9) and add Ctrl+Alt+←/→ for next/previous space.
  - Provide an "…" app menu, or a `MenuBar`, with the Mac menu structure.

## 6.6 P2 — Secondary screens

**21. Context menus — Partial**
- **Tab menu.**
  - Windows has (`MainWindow.xaml`): Pin/Unpin, Add/Remove Favorite, Move to Folder…, Rename…, Back to Pinned URL, Set Pinned URL…, Duplicate, Copy Link, Open in Split View, Move to Space…, Close Other Tabs, Close Tab.
  - Missing versus Mac [§3.3]: Use Page Title, Change Icon…, Share…, Put to Sleep, Unload Tab, Archive Tab; the menu icons; the disabled states for Back/Set Pinned URL.
  - Mac shows Move to Space as a submenu. Windows uses a dialog.
  - "Close Other Tabs" and "Move to Folder…" exist only on Windows.
- **Missing menus.** The site-controls menu, the private-row menu and the space options menu items listed in §3.3.

**22. Drag and drop — Partial**
- **Ported.** Reorder, drop above the divider to pin, drop on a space, drop on a folder (`MainWindow.DragDrop.cs`).
- **Missing.**
  - The insertion indicator (2-pt accent capsule).
  - Drop zone highlights with dashed outlines and an `accent @ 12 %` background.
  - Drag preview styling.
  - The rejection of private tabs.
  - The rules for drops onto favorites [§3.9].

**23. Split view — Partial**
- **Windows.** A ContentDialog picker and a fixed-column layout with spacing 6 (`MainWindow.Extras.cs`).
- **Mac.** A draggable 1-pt divider, minimum pane width 160, a 32-pt header per pane (favicon, title, close "x") with the focused header in `itemSelected`, and a click on a header to focus it [§2.4].

**24. Space editor — Partial**
- **Windows.** A ContentDialog 360 wide (`MainWindow.Spaces.cs:167`) with name, 26 × 26 swatches, icons, and a profile combo with "New profile…".
- **Mac.** A sheet 400 wide, padding 24 [§2.3].
- **Missing on Windows.**
  - The 8-column icon grid of 30-pt cells with the extra 12 symbols.
  - The "or an emoji" field.
  - The rule that disables Delete with one space.
  - The defaults: next palette colour and `nextSpaceIcon()`.

**25. Library popover — Missing as a popover**
- **Windows.** The Library button opens a flyout/menu.
- **Mac.** A 340-wide popover with Downloads | Archive segments, a 260-high body, archive rows of 40 high with "Restore" on hover, the 40 most recent entries, and the empty states quoted in §2.3.

**26. Downloads UI — Missing**
- Windows has no download list or progress UI; WebView2's default download bubble shows instead.
- Mac: saves to ~/Downloads with "name 2.ext" de-duplication, a progress ring on the Library button, cancel and reveal actions [§5.16].

**27. Find bar — Missing.** Mac: 36-pt bar, `magnifyingglass`, "Not found" in red, ⌘G / ⇧⌘G [§2.4].

**28. Zoom — Missing.** Mac: a "125%" badge in the pill and a Zoom HUD capsule (32 high, `regularMaterial`) with − / + / Reset; zoom is remembered per site [§2.4, §4.2 Zoom].

**29. Picture in Picture — Missing** [§4.2 PiP].

**30. Print / Save Page As — Partial.** Windows has Export PDF only (`MainWindow.Extras.cs`). Mac also has Print… and Save Page As (.webarchive); file names are sanitised and capped at 120 characters [§4.2 Print].

**31. Passwords — Partial**
- **Save prompt.** Windows shows an InfoBar (`MainWindow.xaml:171`). Mac shows a 280-wide card [§5.13].
- **Autofill.** Windows uses WebView2's own UI. Mac injects a styled dropdown with the CSS values in §5.14.
- **Password manager.** Windows uses a dialog. Copy clears after 30 s on Windows (`MainWindow.Dialogs.cs:111`, `:121`) and after 60 s on Mac [§5.14].
- **Storage.** DPAPI `passwords.bin` on Windows; Keychain on Mac. This is an acceptable platform mapping.

**32. Site permissions — Missing.** Mac has 6 permission kinds, persisted in `sitepermissions.json`, edited from the site-controls menu and Settings → Privacy [§5.12].

**33. Content blocker**
- **Ported.** The domain list (~80 vs Mac 77, `README.md`) and third-party-only blocking.
- **Partial.** Per-site exceptions are only reachable through the command bar. `Services/ContentBlocker.cs` has no CSS element-hiding rules; Mac hides ad containers with CSS as well [§5.15].

**34. Tab icon picker — Missing.** Mac: Change Icon… opens an emoji / SF-symbol picker for tabs and favorites [§2.13].

**35. History and Bookmarks window — Missing.**
- Mac: a 680 × 560 window opened with ⌘Y; it lists at most 600 rows [§5.3].
- Windows: history only appears in command-bar results.

**36. Import — Partial**
- **Ported.**
  - Chromium browsers (bookmarks, history, passwords) (`Services/ChromiumImporter.cs:24-28`).
  - Arc `StorableSidebar.json` (`Services/ArcImporter.cs:32-47`).
  - Password CSV.
- **Missing.**
  - Arc passwords and cookies.
  - The Dia and ArcX importers.
  - The separate import windows (600 × 720 / 600 × 620) with their step UI.
  - The sensitive-import confirmation sheet, 500 wide [§5.4, §5.19].

**37. Load indicators — Partial**
- **Windows.** One indeterminate bar.
- **Mac.**
  - LoadingBar: 2 pt in the space colour, determinate, shown only while the sidebar is hidden.
  - LoadProgressFill in the pill.
  - LoadArc for background tabs.
  - Timing thresholds from §4.5 (delays before showing and minimum visible time).

**38. Space switching animations — Missing.** Mac: two-finger horizontal swipe between spaces, with a 6-pt threshold and the 1.3 × axis rule, page slide and spring settle [§3.10]. Windows switches instantly. Map the swipe to touchpad horizontal pan / PointerWheelChanged with Shift.

## 6.7 P3 — Modules absent on Windows

`ArcXWin/README.md:25-29` lists these as not ported, or they are absent without being listed. Each needs its full Mac section implemented.

| # | Module | Mac reference | Windows mapping notes |
|---|---|---|---|
| 39 | Morning Briefing (⇧⌘B), HUD design, panels 01–07 | §1.11, §5.5 | full-panel overlay; HUD tokens from `Support/HUD.swift` |
| 40 | Screen Time, Focus, usage limits, interruption screen, status pills | §1.11, §2.11, §4 (Screen Time) | 30-s tick, 300-s idle, 90-day `screentime.json` |
| 41 | Summarise This Page (⌥⌘S) | §1.12, §5.7 | Ollama `127.0.0.1:11434` or Anthropic `/v1/messages`; key in Credential Manager |
| 42 | Copy Citation (MLA 9 / APA 7 / Harvard) | §5.8 | pure logic; port directly |
| 43 | Notes, Reading Queue, Quick Capture, Sessions | §5.6, §2.10 | `workspace.json` |
| 44 | Developer panel (220 high), viewport presets | §5.11 | WebView2 DevTools can stand in for the inspector part |
| 45 | Tab Memory window (760 × 480) | §5.21 | debug only |
| 46 | Web extensions | §1.8, §5.18 | WebView2 `AddBrowserExtensionAsync` per profile |
| 47 | Updates (GitHub `releases/latest`, checksum / signature check, at most once per 24 h) | §5.1 | Windows has release zips but no in-app updater |
| 48 | Welcome Tour (card 340) | §5.2 | first run only |
| 49 | Proxy (space-bar button, Settings tab) | §5.10 | WebView2 `--proxy-server` per environment |

## 6.8 Token differences (`Styles/Theme.xaml` vs `Support/DesignSystem.swift`)

- **Matching.** Every sidebar and surface colour matches [§2.1], with these exceptions:
  - `ArcFloating` light is #FDFDFD on Windows; Mac uses #FEFEFE.
- **Missing on Windows.** The `shadow`, `notification` (red), `privateTint` and `privateWash` tokens.
- **Animation curves.** No Mac animation curve is defined on Windows: `quick` 0.16, `standard` 0.22, `surface` 0.18, `space` 0.30 and the hover 0.12 [§2.1]. Define them as shared storyboard resources before porting screens.
- **Spacing.**
  - The list item vertical margin 0,1 already gives the 2-pt row gap.
  - The favorites gap is 6. It must be 8.
