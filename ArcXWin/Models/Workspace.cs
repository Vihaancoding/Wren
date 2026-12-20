using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ArcXWin.Models;

/// <summary>A profile: its own cookies, logins and site storage (a separate WebView2 user-data folder).</summary>
public sealed class Profile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Personal";
    /// <summary>Folder under %LocalAppData%\ArcX that holds this profile's WebView2 data.</summary>
    public string Folder { get; set; } = "";
}

/// <summary>A Space: a name, color, icon and its own tabs, pinned tabs and favorites, tied to one profile.</summary>
public sealed class Space : INotifyPropertyChanged
{
    public static readonly string[] Palette = { "#7C5CFF", "#FF5C8A", "#FF8A3D", "#F5C542", "#3DD68C", "#2EB8E6", "#5C7CFF", "#8E8E93" };
    public static readonly string[] Icons = { "sparkles", "leaf.fill", "flame.fill", "bolt.fill", "moon.stars.fill", "paintpalette.fill", "cup.and.saucer.fill", "mountain.2.fill", "atom", "tortoise.fill", "hare.fill", "drop.fill" };
    public static readonly string[] LegacyEmoji = { "✨", "🍃", "🔥", "⚡", "🌙", "🎨", "☕", "⛰️", "⚛️", "🐢", "🐇", "💧" };

    private string _name = "Space";
    private string _colorHex = Palette[0];
    private string _icon = Icons[0];

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get => _name; set => Set(ref _name, value); }
    public string ColorHex { get => _colorHex; set => Set(ref _colorHex, value); }
    public string Icon { get => _icon; set => Set(ref _icon, value); }
    public Guid ProfileId { get; set; }
    public Guid? SelectedTabId { get; set; }
    /// <summary>Pinned folders the user collapsed in the sidebar.</summary>
    public HashSet<string> CollapsedFolders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<TabItem> Favorites { get; } = new();
    public ObservableCollection<TabItem> Pinned { get; } = new();
    public ObservableCollection<TabItem> Tabs { get; } = new();

    public IEnumerable<TabItem> AllTabs => Favorites.Concat(Pinned).Concat(Tabs);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(n));
    }
}

// ---- saved form -----------------------------------------------------------------------------------

public sealed record TabRecord(Guid Id, string Url, string Title, string? CustomTitle, string? PinnedUrl, string? FaviconUrl, DateTime LastActive, string? Folder = null);

public sealed record SpaceRecord(Guid Id, string Name, string ColorHex, string Icon, Guid ProfileId,
    List<TabRecord> Favorites, List<TabRecord> Pinned, List<TabRecord> Tabs, Guid? SelectedTabId, List<string>? CollapsedFolders = null);

public sealed record WorkspaceRecord(List<Profile> Profiles, List<SpaceRecord> Spaces, Guid? CurrentSpaceId);

/// <summary>A closed or archived tab, kept so it can be restored (Ctrl+Shift+T, Archive).</summary>
public sealed record ArchivedTab(Guid SpaceId, string Url, string Title, string Reason, DateTime At);
