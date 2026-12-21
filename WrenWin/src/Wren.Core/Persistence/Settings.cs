using System.Text.Json;
using System.Text.Json.Nodes;

namespace Wren.Core.Persistence;

/// <summary>
/// settings.json: the Windows home of every Mac UserDefaults key (spec §4.7). Keys keep the
/// Mac names so an exported Mac preferences dictionary can be imported as is. Unknown keys are
/// preserved on save.
/// </summary>
public sealed class Settings
{
    // Layout and tabs
    public const string SidebarWidthKey = "sidebarWidth";
    public const string TabSleepMinutesKey = "tabSleepMinutes";
    public const string ArchiveAfterHoursKey = "archiveAfterHours";
    public const string PeekLinksFromPinnedTabsKey = "peekLinksFromPinnedTabs";
    public const string AutoPictureInPictureKey = "autoPictureInPicture";
    public const string CollapsedFoldersPrefix = "collapsedFolders.";
    public const string SiteZoomLevelsKey = "siteZoomLevels";
    // Search, blocking, passwords
    public const string SearchEngineKey = "searchEngine";
    public const string ContentBlockerEnabledKey = "contentBlockerEnabled";
    public const string PasswordsEnabledKey = "passwordsEnabled";
    public const string PasswordsNeverSaveKey = "passwordsNeverSave";
    // Developer
    public const string DeveloperModeKey = "developerMode";

    public const double DefaultSidebarWidth = 264;
    public const int DefaultTabSleepMinutes = 10;   // State/TabSleepManager.swift:11
    public const int DefaultArchiveAfterHours = 12; // State/BrowserState.swift:1555

    /// <summary>Choices the Mac offers for archiving, in hours (0 = never).</summary>
    public static readonly IReadOnlyList<int> ArchiveChoices = [12, 24, 24 * 7, 24 * 30, 0];

    private readonly FileStore? _store;
    private readonly JsonObject _values;

    public event Action<string>? Changed;

    private Settings(FileStore? store, JsonObject values)
    {
        _store = store;
        _values = values;
    }

    public static Settings InMemory() => new(null, []);

    public static Settings Load(FileStore store)
    {
        JsonObject? values = null;
        var path = store.PathOf(FileStore.SettingsFile);
        if (File.Exists(path))
        {
            try { values = JsonNode.Parse(File.ReadAllText(path)) as JsonObject; }
            catch (JsonException) { values = null; }
        }
        return new Settings(store, values ?? []);
    }

    public void Save() => _store?.Save(FileStore.SettingsFile, _values.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

    // Typed accessors for the keys the core uses. Missing or mistyped values fall back to the Mac default.

    public double SidebarWidth
    {
        get => GetDouble(SidebarWidthKey) ?? DefaultSidebarWidth;
        set => Set(SidebarWidthKey, value);
    }

    /// <summary>Minutes before a background tab sleeps; 0 = never.</summary>
    public int TabSleepMinutes
    {
        get => GetInt(TabSleepMinutesKey) ?? DefaultTabSleepMinutes;
        set => Set(TabSleepMinutesKey, value);
    }

    /// <summary>Hours before an unused Today tab is archived at launch; 0 = never.</summary>
    public int ArchiveAfterHours
    {
        get => GetInt(ArchiveAfterHoursKey) ?? DefaultArchiveAfterHours;
        set => Set(ArchiveAfterHoursKey, value);
    }

    public bool PeekLinksFromPinnedTabs
    {
        get => GetBool(PeekLinksFromPinnedTabsKey) ?? true;
        set => Set(PeekLinksFromPinnedTabsKey, value);
    }

    public bool AutoPictureInPicture
    {
        get => GetBool(AutoPictureInPictureKey) ?? true;
        set => Set(AutoPictureInPictureKey, value);
    }

    public string SearchEngine
    {
        get => GetString(SearchEngineKey) ?? "google";
        set => Set(SearchEngineKey, value);
    }

    public bool ContentBlockerEnabled
    {
        get => GetBool(ContentBlockerEnabledKey) ?? true;
        set => Set(ContentBlockerEnabledKey, value);
    }

    public bool PasswordsEnabled
    {
        get => GetBool(PasswordsEnabledKey) ?? true;
        set => Set(PasswordsEnabledKey, value);
    }

    public bool DeveloperMode
    {
        get => GetBool(DeveloperModeKey) ?? true;
        set => Set(DeveloperModeKey, value);
    }

    public IReadOnlySet<string> CollapsedFolders(Guid spaceId) =>
        (_values[CollapsedFoldersKey(spaceId)] as JsonArray)?
            .Select(n => n?.GetValueKind() == JsonValueKind.String ? n.GetValue<string>() : null)
            .OfType<string>()
            .ToHashSet() ?? [];

    public void SetCollapsedFolders(Guid spaceId, IEnumerable<string> folders)
    {
        var array = new JsonArray();
        foreach (var folder in folders.Order(StringComparer.Ordinal)) array.Add((JsonNode?)JsonValue.Create(folder));
        _values[CollapsedFoldersKey(spaceId)] = array;
        Changed?.Invoke(CollapsedFoldersKey(spaceId));
    }

    private static string CollapsedFoldersKey(Guid spaceId) =>
        CollapsedFoldersPrefix + spaceId.ToString("D").ToUpperInvariant();

    /// <summary>Per-site zoom (Support/SiteZoom.swift): host → level; 1.0 is never stored.</summary>
    public double? SiteZoom(string host) =>
        AsDouble((_values[SiteZoomLevelsKey] as JsonObject)?[host]);

    public void SetSiteZoom(string host, double? level)
    {
        if (_values[SiteZoomLevelsKey] is not JsonObject map)
        {
            map = [];
            _values[SiteZoomLevelsKey] = map;
        }
        if (level is null || Math.Abs(level.Value - 1) < 0.0001) map.Remove(host);
        else map[host] = level.Value;
        Changed?.Invoke(SiteZoomLevelsKey);
    }

    // Generic access for keys owned by later features.
    public JsonNode? this[string key]
    {
        get => _values[key];
        set
        {
            _values[key] = value;
            Changed?.Invoke(key);
        }
    }

    private void Set(string key, JsonNode? value)
    {
        _values[key] = value;
        Changed?.Invoke(key);
    }

    private int? GetInt(string key) =>
        GetDouble(key) is double d && d == Math.Floor(d) && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;

    /// <summary>
    /// Numbers set in code are stored as their CLR type (int, double…), numbers read from disk
    /// as JSON elements; this reads either.
    /// </summary>
    private double? GetDouble(string key) => AsDouble(_values[key]);

    private static double? AsDouble(JsonNode? node)
    {
        if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return null;
        if (v.TryGetValue(out double d)) return d;
        if (v.TryGetValue(out int i)) return i;
        if (v.TryGetValue(out long l)) return l;
        if (v.TryGetValue(out float f)) return f;
        if (v.TryGetValue(out decimal m)) return (double)m;
        return null;
    }

    private bool? GetBool(string key) =>
        _values[key] is JsonValue v && v.TryGetValue(out bool b) ? b : null;

    private string? GetString(string key) =>
        _values[key] is JsonValue v && v.TryGetValue(out string? s) ? s : null;
}
