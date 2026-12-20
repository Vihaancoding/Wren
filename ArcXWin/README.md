# ArcX for Windows

WinUI 3 (C#) shell around **WebView2**, the Edge/Chromium engine that ships with Windows 11.
No browser is bundled: tabs share the system WebView2 runtime. Each profile has its own browser
process group and data folder.

## Ported from the macOS app

* **Spaces and profiles.** Each space has its own color, icon, favorites grid, pinned tabs and tabs, and uses one profile
  (separate cookies, logins and site storage). Switch with the space bar or Alt+1..9; create, edit and delete spaces; the sidebar
  is washed in the space's color. Settings lists, renames and deletes profiles.
* **Sidebar.** Nav row, URL pill (opens the command bar), 2-column favorites, pinned tabs above a divider, Today tabs with Tidy and Clear, tab context menu
  (pin, favorite, rename, back to pinned URL, set pinned URL, duplicate, copy link, split view, move to space, close others).
* **Command bar** (Ctrl+T / Ctrl+L / Ctrl+K): Suggestions, Tabs (all spaces), Spaces, Bookmarks, History and Commands; `>archive` lists the archive.
* **Start page**: greeting, one search field, space chips, pinned tiles, recent sites.
* **Search engine**: Google by default; DuckDuckGo, Bing, Ecosia in Settings. Same URL-vs-search rules as the Mac `URLParser`.
* **Archive**: closed, tidied, cleared and unused tabs (12 h by default) are archived and restorable; Ctrl+Shift+T reopens the last closed tab.
* **Tab sleeping**: background tabs drop to low memory and suspend; after N minutes (default 10) the WebView2 is closed. Tabs playing audio never sleep.
* **Peek**: Shift-click a link, or click a link from a pinned tab or favorite to another site. Esc closes it; the expand button keeps it as a tab.
* **History per profile** (spaces sharing a profile share it), **drag and drop** (reorder, drop above the divider to pin, drop on a space icon to move, drop on a folder to file a tab) and **folders in pinned tabs** (collapsible, Arc's pinned folders import).
* **Split view** (Ctrl+Shift+=), **content blocking** (same ~80 ad/tracker domains, per-site exceptions via the command bar),
  **passwords** (save prompt, autofill, DPAPI-encrypted store), fullscreen video, Export as PDF.
* **Import**: bookmarks, history and passwords from Chrome, Edge, Brave, Vivaldi and Chromium; Arc's `StorableSidebar.json` (spaces, pinned, tabs, favorites); passwords CSV.

## Not ported yet

Briefing, Screen Time and limits, Focus, the site gate / Ollama features, page summaries and citations, the developer panel,
the Tab Memory debug window, and the
Arc-cookie/password import. Passkeys use WebView2's own Windows Hello support. Web extensions aren't hosted.

## Run it

Download `ArcX-Windows-x64.zip` (or `ARM64`) from the repo's **Releases** page (the `windows-latest` release), unzip, run `ArcX.exe`.
It is self-contained and needs only the Edge WebView2 Runtime (already on Windows 11).

## Build

```powershell
dotnet build ArcXWin/ArcXWin.csproj -c Debug -p:Platform=x64
```
