using System.Text.Json;
using ArcXWin.Models;

namespace ArcXWin.Services;

/// <summary>Bookmarks and history, kept as small JSON files next to the session.</summary>
public static class LibraryStore
{
    private static string BookmarksPath => Path.Combine(SessionStore.DataFolder, "bookmarks.json");
    private static string LegacyHistoryPath => Path.Combine(SessionStore.DataFolder, "history.json");
    private static string HistoryPath(Guid profile) => Path.Combine(SessionStore.DataFolder, $"history-{profile:N}.json");

    public static List<BookmarkNode> LoadBookmarks() => Read<List<BookmarkNode>>(BookmarksPath) ?? new();
    /// <summary>History belongs to a profile. The first profile adopts the old single history.json.</summary>
    public static List<HistoryEntry> LoadHistory(Guid profile, bool adoptLegacy)
    {
        var own = Read<List<HistoryEntry>>(HistoryPath(profile));
        if (own is not null) return own;
        return adoptLegacy ? Read<List<HistoryEntry>>(LegacyHistoryPath) ?? new() : new();
    }
    public static void SaveBookmarks(List<BookmarkNode> v) => Write(BookmarksPath, v);
    public static void SaveHistory(Guid profile, List<HistoryEntry> v) => Write(HistoryPath(profile), v);

    /// <summary>Adds entries, keeping one per URL (most recent visit wins, visit counts add up).</summary>
    public static List<HistoryEntry> MergeHistory(IEnumerable<HistoryEntry> existing, IEnumerable<HistoryEntry> incoming) =>
        existing.Concat(incoming)
            .GroupBy(h => h.Url)
            .Select(g =>
            {
                var latest = g.OrderByDescending(h => h.LastVisit).First();
                return latest with { Visits = g.Sum(h => h.Visits) };
            })
            .OrderByDescending(h => h.LastVisit)
            .ToList();

    private static T? Read<T>(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default; }
        catch (Exception e) when (e is IOException or JsonException) { return default; }
    }

    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(SessionStore.DataFolder);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value));
        File.Move(tmp, path, overwrite: true);
    }
}
