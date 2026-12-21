using System.Text.Json.Serialization;

namespace Wren.Core.Models;

// Persistent records, field for field the same as the Mac app's Codable structs
// (Wren/Models/Records.swift). Property names are the Swift names; optional Swift fields are
// nullable here and omitted from JSON when null, exactly like Swift's JSONEncoder.
// URLs are kept as strings so a Mac file round-trips without normalisation.

/// A tab as saved in session.json and used by "reopen closed tab" (Records.swift:4-23).
public sealed class TabRecord
{
    [JsonPropertyName("id")] public Guid Id { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("faviconURL")] public string? FaviconUrl { get; set; }
    [JsonPropertyName("folder")] public string? Folder { get; set; }
    [JsonPropertyName("scrollY")] public double? ScrollY { get; set; }
    [JsonPropertyName("zoom")] public double? Zoom { get; set; }
    /// <summary>Opaque engine session state (base64 in JSON). Mac WebKit state is ignored on Windows.</summary>
    [JsonPropertyName("interactionState")] public byte[]? InteractionState { get; set; }
    [JsonPropertyName("lastActive")] public DateTimeOffset? LastActive { get; set; }
    [JsonPropertyName("customIcon")] public string? CustomIcon { get; set; }
    [JsonPropertyName("customIconColor")] public string? CustomIconColor { get; set; }
    [JsonPropertyName("pinnedURL")] public string? PinnedUrl { get; set; }
    [JsonPropertyName("customTitle")] public string? CustomTitle { get; set; }
}

/// <summary>Records.swift:25-30.</summary>
public sealed class ProfileRecord
{
    [JsonPropertyName("id")] public Guid Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("arcProfile")] public string? ArcProfile { get; set; }
}

/// <summary>Records.swift:32-46.</summary>
public sealed class SpaceRecord
{
    [JsonPropertyName("id")] public Guid Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("colorHex")] public string ColorHex { get; set; } = "";
    [JsonPropertyName("icon")] public string Icon { get; set; } = "";
    [JsonPropertyName("profileID")] public Guid? ProfileId { get; set; }
    /// <summary>Version 1 sessions only; migrated to a profile by <see cref="SessionRecord.Normalized"/>.</summary>
    [JsonPropertyName("dataStoreID")] public Guid? DataStoreId { get; set; }
    [JsonPropertyName("arcProfile")] public string? ArcProfile { get; set; }
    [JsonPropertyName("pinned")] public List<TabRecord> Pinned { get; set; } = [];
    [JsonPropertyName("tabs")] public List<TabRecord> Tabs { get; set; } = [];
    [JsonPropertyName("selectedTabID")] public Guid? SelectedTabId { get; set; }
    /// <summary>Missing before version 3.</summary>
    [JsonPropertyName("favorites")] public List<Bookmark>? Favorites { get; set; }
}

/// <summary>Bookmark and favorite (Records.swift:127-134).</summary>
public sealed class Bookmark
{
    [JsonPropertyName("id")] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("folder")] public string? Folder { get; set; }
    [JsonPropertyName("customIcon")] public string? CustomIcon { get; set; }
    [JsonPropertyName("customIconColor")] public string? CustomIconColor { get; set; }

    public Bookmark Clone() => (Bookmark)MemberwiseClone();
}

/// <summary>Records.swift:136-143.</summary>
public sealed class HistoryEntry
{
    [JsonPropertyName("id")] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
    /// <summary>null = entries from before profiles; they belong to the first profile.</summary>
    [JsonPropertyName("profileID")] public Guid? ProfileId { get; set; }
}

/// <summary>Why a tab left the sidebar (Records.swift:146-159). Serialized as the Swift raw value.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClosedReason>))]
public enum ClosedReason
{
    [JsonStringEnumMemberName("closed")] Closed,
    [JsonStringEnumMemberName("archived")] Archived,
    [JsonStringEnumMemberName("tidied")] Tidied,
    [JsonStringEnumMemberName("cleared")] Cleared,
    [JsonStringEnumMemberName("inactive")] Inactive,
}

public static class ClosedReasonExtensions
{
    /// <summary>The label shown in the Archive (Records.swift:149-158).</summary>
    public static string Label(this ClosedReason reason) => reason switch
    {
        ClosedReason.Closed => "Closed",
        ClosedReason.Archived => "Archived",
        ClosedReason.Tidied => "Tidied",
        ClosedReason.Cleared => "Cleared",
        ClosedReason.Inactive => "Unused for a while",
        _ => "Closed",
    };
}

/// <summary>A tab that left the sidebar (Records.swift:163-178).</summary>
public sealed class ArchivedTab
{
    [JsonPropertyName("id")] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("faviconURL")] public string? FaviconUrl { get; set; }
    [JsonPropertyName("spaceName")] public string SpaceName { get; set; } = "";
    [JsonPropertyName("archivedAt")] public DateTimeOffset ArchivedAt { get; set; }
    [JsonPropertyName("customIcon")] public string? CustomIcon { get; set; }
    [JsonPropertyName("customIconColor")] public string? CustomIconColor { get; set; }
    [JsonPropertyName("customTitle")] public string? CustomTitle { get; set; }
    [JsonPropertyName("tabID")] public Guid? TabId { get; set; }
    [JsonPropertyName("spaceID")] public Guid? SpaceId { get; set; }
    [JsonPropertyName("reason")] public ClosedReason? Reason { get; set; }
    [JsonPropertyName("wasPinned")] public bool? WasPinned { get; set; }
}

/// <summary>session.json (Records.swift:48-125).</summary>
public sealed class SessionRecord
{
    public const int CurrentVersion = 3;

    [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
    [JsonPropertyName("profiles")] public List<ProfileRecord>? Profiles { get; set; }
    [JsonPropertyName("spaces")] public List<SpaceRecord> Spaces { get; set; } = [];
    [JsonPropertyName("selectedSpaceID")] public Guid? SelectedSpaceId { get; set; }
    /// <summary>Versions 1 and 2 only. Written as an empty list so older Mac builds can read the file.</summary>
    [JsonPropertyName("favorites")] public List<Bookmark>? Favorites { get; set; }
    [JsonPropertyName("sidebarVisible")] public bool SidebarVisible { get; set; } = true;

    /// <summary>
    /// Makes the session self-consistent, exactly as SessionRecord.normalized() on the Mac
    /// (Records.swift:68-124): at least one profile and one space exist, every space points at
    /// an existing profile, a version 1 space becomes a profile of its own, and legacy global
    /// favorites move to the selected space only. Returns a new object; this one is unchanged.
    /// </summary>
    public SessionRecord Normalized(Func<Guid>? newId = null)
    {
        newId ??= Guid.NewGuid;
        var result = SessionJson.DeepCopy(this);
        var profiles = result.Profiles ?? [];
        var known = new HashSet<Guid>(profiles.Select(p => p.Id));

        foreach (var space in result.Spaces)
        {
            if (space.ProfileId is Guid id && known.Contains(id))
            {
                // Already consistent.
            }
            else if (space.DataStoreId is Guid legacy && space.ProfileId is null)
            {
                if (known.Add(legacy))
                {
                    profiles.Add(new ProfileRecord { Id = legacy, Name = space.Name, ArcProfile = space.ArcProfile });
                }
                space.ProfileId = legacy;
            }
            else
            {
                space.ProfileId = null;
            }
            space.DataStoreId = null;
            space.ArcProfile = null;
        }

        if (profiles.Count == 0)
        {
            profiles.Add(new ProfileRecord { Id = newId(), Name = "Default" });
        }
        foreach (var space in result.Spaces.Where(s => s.ProfileId is null))
        {
            space.ProfileId = profiles[0].Id;
        }
        if (result.Spaces.Count == 0)
        {
            result.Spaces.Add(new SpaceRecord
            {
                Id = newId(),
                Name = "Personal",
                ColorHex = SpaceDefaults.Palette[0],
                Icon = SpaceDefaults.Icons[0],
                ProfileId = profiles[0].Id,
            });
        }
        if (!result.Spaces.Any(s => s.Id == result.SelectedSpaceId))
        {
            result.SelectedSpaceId = result.Spaces[0].Id;
        }
        if (result.Favorites is { Count: > 0 } legacyFavorites)
        {
            var selected = result.Spaces.FirstOrDefault(s => s.Id == result.SelectedSpaceId);
            if (selected is not null)
            {
                var owned = selected.Favorites ?? [];
                foreach (var favorite in legacyFavorites.Where(f => !owned.Any(o => o.Url == f.Url)))
                {
                    owned.Add(favorite);
                }
                selected.Favorites = owned;
            }
        }
        result.Favorites = null;
        result.Profiles = profiles;
        result.Version = CurrentVersion;
        return result;
    }
}

/// <summary>Default space colours and icons (Models/Space.swift:7-17).</summary>
public static class SpaceDefaults
{
    public static readonly IReadOnlyList<string> Palette =
        ["#7C5CFF", "#FF5C8A", "#FF8A3D", "#F5C542", "#3DD68C", "#2EB8E6", "#5C7CFF", "#8E8E93"];

    public static readonly IReadOnlyList<string> Icons =
    [
        "sparkles", "leaf.fill", "flame.fill", "bolt.fill", "moon.stars.fill", "paintpalette.fill",
        "cup.and.saucer.fill", "mountain.2.fill", "atom", "tortoise.fill", "hare.fill", "drop.fill",
    ];

    /// <summary>Older placeholder icons that are swapped for a distinct one.</summary>
    public static readonly IReadOnlySet<string> GenericIcons =
        new HashSet<string> { "person.fill", "graduationcap.fill", "circle.fill" };
}
