using System.Text.Json;

namespace ArcXWin.Services;

public enum SearchEngine { Google, DuckDuckGo, Bing, Ecosia }

/// <summary>User settings, saved to settings.json. Defaults match the macOS app (Google, 10 min sleep, 12 h archive).</summary>
public sealed class AppSettings
{
    public string SearchEngine { get; set; } = nameof(Services.SearchEngine.Google);
    public int SleepMinutes { get; set; } = 10;
    public int ArchiveHours { get; set; } = 12;
    public bool ContentBlocking { get; set; } = true;
    public bool PasswordsEnabled { get; set; } = true;
    public List<string> AllowedAdSites { get; set; } = new();

    public static AppSettings Current { get; private set; } = Load();

    private static string FilePath => Path.Combine(SessionStore.DataFolder, "settings.json");

    public SearchEngine Engine =>
        Enum.TryParse<SearchEngine>(SearchEngine, out var e) ? e : Services.SearchEngine.Google;

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(SessionStore.DataFolder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException) { /* best effort */ }
    }

    private static AppSettings Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or JsonException) { return new(); }
    }
}
