using System.Collections.ObjectModel;
using System.Text.Json;
using ArcXWin.Models;

namespace ArcXWin.Services;

/// <summary>Profiles, spaces and their tabs in workspace.json, plus the archive of closed tabs.</summary>
public static class WorkspaceStore
{
    private static string WorkspacePath => Path.Combine(SessionStore.DataFolder, "workspace.json");
    private static string ArchivePath => Path.Combine(SessionStore.DataFolder, "archive.json");

    public static string ProfileDataPath(Profile p) => Path.Combine(SessionStore.DataFolder, p.Folder);

    public static (List<Profile> Profiles, List<Space> Spaces, Guid? Current) Load()
    {
        WorkspaceRecord? rec = null;
        try { if (File.Exists(WorkspacePath)) rec = JsonSerializer.Deserialize<WorkspaceRecord>(File.ReadAllText(WorkspacePath)); }
        catch (Exception e) when (e is IOException or JsonException) { }

        var profiles = rec?.Profiles ?? new();
        var spaces = new List<Space>();
        if (rec?.Spaces is { Count: > 0 })
        {
            foreach (var r in rec.Spaces)
            {
                var s = new Space { Id = r.Id, Name = r.Name, ColorHex = r.ColorHex, Icon = Array.IndexOf(Space.LegacyEmoji, r.Icon) is var li and >= 0 ? Space.Icons[li] : r.Icon, ProfileId = r.ProfileId, SelectedTabId = r.SelectedTabId };
                foreach (var f in r.CollapsedFolders ?? new()) s.CollapsedFolders.Add(f);
                Fill(s.Favorites, r.Favorites, s.ProfileId, true);
                Fill(s.Pinned, r.Pinned, s.ProfileId, true);
                Fill(s.Tabs, r.Tabs, s.ProfileId, false);
                spaces.Add(s);
            }
        }
        if (profiles.Count == 0)
            profiles.Add(new Profile { Name = "Personal", Folder = "WebView2" });   // first profile keeps the original data folder
        if (spaces.Count == 0)
            spaces.Add(new Space { Name = "Home", ColorHex = Space.Palette[0], Icon = Space.Icons[0], ProfileId = profiles[0].Id });
        foreach (var s in spaces.Where(s => profiles.All(p => p.Id != s.ProfileId))) s.ProfileId = profiles[0].Id;
        return (profiles, spaces, rec?.CurrentSpaceId);
    }

    private static void Fill(ObservableCollection<TabItem> into, List<TabRecord>? records, Guid profileId, bool pinned)
    {
        foreach (var t in records ?? new())
            into.Add(new TabItem
            {
                Id = t.Id, Url = t.Url, Title = t.Title, CustomTitle = t.CustomTitle, PinnedUrl = t.PinnedUrl,
                FaviconUrl = t.FaviconUrl, LastActive = t.LastActive, ProfileId = profileId, IsPinned = pinned, Folder = pinned ? t.Folder : null
            });
    }

    private static List<TabRecord> Rec(IEnumerable<TabItem> tabs) =>
        tabs.Select(t => new TabRecord(t.Id, t.Url, t.Title, t.CustomTitle, t.PinnedUrl, t.FaviconUrl, t.LastActive, t.Folder)).ToList();

    public static void Save(IEnumerable<Profile> profiles, IEnumerable<Space> spaces, Space? current)
    {
        try
        {
            Directory.CreateDirectory(SessionStore.DataFolder);
            var rec = new WorkspaceRecord(profiles.ToList(),
                spaces.Select(s => new SpaceRecord(s.Id, s.Name, s.ColorHex, s.Icon, s.ProfileId, Rec(s.Favorites), Rec(s.Pinned), Rec(s.Tabs), s.SelectedTabId, s.CollapsedFolders.ToList())).ToList(),
                current?.Id);
            var tmp = WorkspacePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(rec));
            File.Move(tmp, WorkspacePath, overwrite: true);
        }
        catch (IOException) { /* best effort */ }
    }

    public static List<ArchivedTab> LoadArchive()
    {
        try { return File.Exists(ArchivePath) ? JsonSerializer.Deserialize<List<ArchivedTab>>(File.ReadAllText(ArchivePath)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or JsonException) { return new(); }
    }

    public static void SaveArchive(List<ArchivedTab> list)
    {
        try
        {
            Directory.CreateDirectory(SessionStore.DataFolder);
            File.WriteAllText(ArchivePath, JsonSerializer.Serialize(list.OrderByDescending(a => a.At).Take(500).ToList()));
        }
        catch (IOException) { }
    }
}
