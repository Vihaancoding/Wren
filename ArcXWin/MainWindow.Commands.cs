using ArcXWin.Models;
using ArcXWin.Services;
using ArcXWin.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ArcXWin;

public sealed record Suggestion(string Url, string Title);

public sealed partial class MainWindow
{
    private bool _newTabMode;

    private void OpenFromBar(string url)
    {
        if (_newTabMode) OpenInNewTab(url); else NavigateCurrent(url);
    }

    private async Task GoToTabAsync(TabItem tab)
    {
        var space = OwnerOf(tab);
        if (space is null) return;
        if (space != _space) await ActivateSpaceAsync(space);
        await SelectTabAsync(tab);
    }

    private List<CommandItem> BuildItems(string raw)
    {
        var q = raw.Trim();
        var list = new List<CommandItem>();

        if (q.StartsWith('>'))
        {
            var rest = q[1..].Trim();
            if (rest.StartsWith("archive", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var a in _archive.Take(40))
                {
                    var item = a;
                    list.Add(new CommandItem
                    {
                        Kind = "Archive", Glyph = "🗂", Title = string.IsNullOrWhiteSpace(a.Title) ? a.Url : a.Title,
                        Subtitle = $"{a.Reason}, {a.At.ToLocalTime():g}", Run = () => RestoreArchived(item)
                    });
                }
                if (list.Count == 0) list.Add(new CommandItem { Kind = "Archive", Glyph = "🗂", Title = "Nothing archived yet" });
                return list;
            }
            q = rest;
        }

        var terms = q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Match(string a, string b = "")
        {
            if (terms.Length == 0) return true;
            var hay = (a + " " + b).ToLowerInvariant();
            return terms.All(t => hay.Contains(t));
        }

        if (q.Length > 0)
        {
            var url = UrlParser.FromInput(q);
            if (url is not null)
                list.Add(new CommandItem { Kind = "Suggestions", Glyph = "🌐", Title = "Go to " + (Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url), Subtitle = url, Run = () => OpenFromBar(url) });
            list.Add(new CommandItem { Kind = "Suggestions", Glyph = "🔍", Title = $"Search {UrlParser.EngineName} for \"{q}\"", Run = () => OpenFromBar(UrlParser.SearchUrl(q)) });
        }

        var tabs = (q.Length == 0 ? _space.Pinned.Concat(_space.Tabs) : _spaces.SelectMany(s => s.AllTabs))
            .Where(t => t != _current && Match(t.DisplayTitle, t.Url)).Take(6).ToList();
        foreach (var t in tabs)
        {
            var tab = t;
            list.Add(new CommandItem { Kind = "Tabs", Glyph = "🗔", Title = t.DisplayTitle, Subtitle = OwnerOf(t)?.Name ?? "", Run = () => _ = GoToTabAsync(tab) });
        }

        if (q.Length > 0)
            foreach (var s in _spaces.Where(s => s != _space && Match(s.Name)).Take(3))
            {
                var space = s;
                list.Add(new CommandItem { Kind = "Spaces", Glyph = s.Icon, Title = "Switch to " + s.Name, Run = () => _ = ActivateSpaceAsync(space) });
            }

        if (q.Length >= 2)
        {
            foreach (var b in _bookmarkFlat.Where(b => Match(b.Url, b.Title)).Take(3))
            {
                var url = b.Url;
                list.Add(new CommandItem { Kind = "Bookmarks", Glyph = "★", Title = string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title, Subtitle = b.Url, Run = () => OpenFromBar(url) });
            }
            foreach (var h in _history.Values.Where(h => Match(h.Url, h.Title)).OrderByDescending(h => h.Visits).ThenByDescending(h => h.LastVisit).Take(5))
            {
                var url = h.Url;
                list.Add(new CommandItem { Kind = "History", Glyph = "🕘", Title = string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title, Subtitle = h.Url, Run = () => OpenFromBar(url) });
            }
        }

        var cur = _current;
        var commands = new List<(string Title, string Glyph, Action Run)>
        {
            ("New Space", "➕", async () => await NewSpaceAsync()),
            ("Space Settings", "⚙", async () => { if (await ShowSpaceDialogAsync(_space)) await ActivateSpaceAsync(_space); }),
            ("Show Archive", "🗂", () => ShowCommandBar(newTab: false, initial: ">archive")),
            ("Reopen Closed Tab", "↩", ReopenClosed),
            ("Tidy Tabs", "🧹", () => Tidy_Click(this, null!)),
            ("Clear Tabs", "🧼", () => Clear_Click(this, null!)),
            ("Toggle Sidebar", "▭", () => SetSidebarHidden(!_sidebarHidden)),
            ("Split View", "◫", async () => await ToggleSplitAsync()),
            ("Export Page as PDF", "📄", () => ExportPdf_Click(this, null!)),
            ("Import from Another Browser", "⇩", () => Import_Click(this, null!)),
            ("Import from Arc", "⇩", () => ImportArc_Click(this, null!)),
            ("Import Passwords from CSV", "⇩", () => ImportPasswordsCsv_Click(this, null!)),
            ("Saved Passwords", "🔑", () => Passwords_Click(this, null!)),
            ("Settings", "⚙", () => Settings_Click(this, null!)),
        };
        if (cur is not null)
        {
            commands.Insert(0, ("Reload Page", "⟳", () => Reload_Click(this, null!)));
            commands.Insert(1, ("Bookmark This Page", "★", ToggleBookmark));
            commands.Insert(2, ("Rename Tab", "✎", () => Rename_Click(new Button { Tag = cur }, null!)));
            commands.Insert(3, (_space.Pinned.Contains(cur) ? "Unpin Tab" : "Pin Tab", "📌", () => TogglePin_Click(new Button { Tag = cur }, null!)));
            commands.Insert(4, (_space.Favorites.Contains(cur) ? "Remove from Favorites" : "Add to Favorites", "♥", () => ToggleFavorite_Click(new Button { Tag = cur }, null!)));
            commands.Insert(5, ("Copy Link", "🔗", () => CopyLink_Click(new Button { Tag = cur }, null!)));
            commands.Insert(6, ("Close Tab", "✕", () => CloseTab(cur)));
            if (cur.IsPinned && cur.PinnedUrl is not null)
                commands.Insert(7, ("Back to Pinned URL", "⌂", () => BackToPinned_Click(new Button { Tag = cur }, null!)));
            if (Uri.TryCreate(cur.Url, UriKind.Absolute, out var cu) && cu.Host.Length > 0)
            {
                var host = cu.Host;
                var allowed = AppSettings.Current.AllowedAdSites.Contains(host);
                commands.Add((allowed ? $"Block Ads on {host}" : $"Allow Ads on {host}", "🛡", () =>
                {
                    var set = AppSettings.Current.AllowedAdSites;
                    if (allowed) set.Remove(host); else set.Add(host);
                    AppSettings.Save();
                    cur.View?.CoreWebView2?.Reload();
                }));
            }
        }
        var shown = commands.Where(c => q.Length == 0 ? true : Match(c.Title)).Take(q.Length == 0 ? 8 : 6);
        foreach (var c in shown)
        {
            var run = c.Run;
            list.Add(new CommandItem { Kind = "Commands", Glyph = c.Glyph, Title = c.Title, Run = run });
        }
        return list;
    }

    private void RestoreArchived(ArchivedTab a)
    {
        _archive.Remove(a);
        WorkspaceStore.SaveArchive(_archive);
        var space = _spaces.FirstOrDefault(s => s.Id == a.SpaceId) ?? _space;
        var t = AddTab(a.Url, space);
        _ = GoToTabAsync(t);
    }

    // ---- bookmarks -----------------------------------------------------------------------------------

    private void UpdateStar()
    {
        var on = _current is not null && _bookmarkFlat.Any(b => b.Url == _current.Url);
        StarBtn.Content = on ? "\uE735" : "\uE734";
    }

    private void ToggleBookmark()
    {
        if (_current is null || !_current.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        var roots = LibraryStore.LoadBookmarks();
        var url = _current.Url;
        if (_bookmarkFlat.Any(b => b.Url == url))
        {
            void Strip(List<BookmarkNode> list)
            {
                list.RemoveAll(n => n.Url == url);
                foreach (var n in list) if (n.Children is not null) Strip(n.Children);
            }
            Strip(roots);
        }
        else
        {
            var folder = roots.FirstOrDefault(n => n.Name == "Bookmarks" && n.Children is not null);
            if (folder is null) { folder = new BookmarkNode { Name = "Bookmarks", Children = new() }; roots.Insert(0, folder); }
            folder.Children!.Add(new BookmarkNode { Name = _current.DisplayTitle, Url = url });
        }
        LibraryStore.SaveBookmarks(roots);
        RebuildBookmarkIndex();
    }

    private void Star_Click(object s, RoutedEventArgs e) => ToggleBookmark();

    /// Library button: bookmarks, recent history and the archive in one menu.
    private void Library_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();

        var bm = new MenuFlyoutSubItem { Text = "Bookmarks" };
        var roots = LibraryStore.LoadBookmarks();
        if (roots.Count == 0) bm.Items.Add(new MenuFlyoutItem { Text = "No bookmarks yet (Ctrl+D)", IsEnabled = false });
        foreach (var n in roots) AddBookmarkItems(bm.Items, n);
        flyout.Items.Add(bm);

        var hist = new MenuFlyoutSubItem { Text = "History" };
        foreach (var h in _history.Values.OrderByDescending(h => h.LastVisit).Take(15))
        {
            var url = h.Url;
            var item = new MenuFlyoutItem { Text = Trim(string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title) };
            item.Click += (_, _) => OpenInNewTab(url);
            hist.Items.Add(item);
        }
        if (hist.Items.Count == 0) hist.Items.Add(new MenuFlyoutItem { Text = "Nothing yet", IsEnabled = false });
        flyout.Items.Add(hist);

        var arch = new MenuFlyoutSubItem { Text = "Archive" };
        foreach (var a in _archive.Take(15))
        {
            var item = a;
            var mi = new MenuFlyoutItem { Text = Trim(string.IsNullOrWhiteSpace(a.Title) ? a.Url : a.Title) };
            mi.Click += (_, _) => RestoreArchived(item);
            arch.Items.Add(mi);
        }
        if (arch.Items.Count == 0) arch.Items.Add(new MenuFlyoutItem { Text = "Nothing archived", IsEnabled = false });
        flyout.Items.Add(arch);

        flyout.Items.Add(new MenuFlyoutSeparator());
        var imp = new MenuFlyoutItem { Text = "Import from another browser..." };
        imp.Click += (_, _) => Import_Click(this, null!);
        flyout.Items.Add(imp);
        var arc = new MenuFlyoutItem { Text = "Import from Arc..." };
        arc.Click += (_, _) => ImportArc_Click(this, null!);
        flyout.Items.Add(arc);
        var csv = new MenuFlyoutItem { Text = "Import passwords from CSV..." };
        csv.Click += (_, _) => ImportPasswordsCsv_Click(this, null!);
        flyout.Items.Add(csv);
        var pw = new MenuFlyoutItem { Text = "Saved passwords..." };
        pw.Click += (_, _) => Passwords_Click(this, null!);
        flyout.Items.Add(pw);
        flyout.ShowAt((FrameworkElement)sender);
    }

    private static string Trim(string s) => s.Length > 60 ? s[..60] + "..." : s;

    private void AddBookmarkItems(IList<MenuFlyoutItemBase> into, BookmarkNode node)
    {
        if (node.Url is { } url)
        {
            var item = new MenuFlyoutItem { Text = Trim(node.Name) };
            item.Click += (_, _) => OpenInNewTab(url);
            into.Add(item);
        }
        else if (node.Children is { Count: > 0 } kids)
        {
            var sub = new MenuFlyoutSubItem { Text = node.Name };
            foreach (var k in kids) AddBookmarkItems(sub.Items, k);
            into.Add(sub);
        }
    }
}
