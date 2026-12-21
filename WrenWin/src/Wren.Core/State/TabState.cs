using Wren.Core.Models;
using Wren.Core.Rules;

namespace Wren.Core.State;

/// <summary>
/// A browser tab (Models/Tab.swift). The web view itself lives in the platform layer; the
/// core only knows whether the tab is awake. A sleeping tab keeps its URL, title, favicon,
/// scroll position, engine session state and (in the platform layer) a snapshot.
/// </summary>
public sealed class TabState : Observable
{
    private string? _url;
    private string _title;
    private string? _faviconUrl;
    private bool _isPinned;
    private string? _pinnedUrl;
    private string? _folder;
    private string? _customIcon;
    private string? _customIconColor;
    private string? _customTitle;
    private bool _isLoading;
    private double _progress;
    private bool _canGoBack;
    private bool _canGoForward;
    private double _zoom = 1;
    private bool _isAwake;
    private bool _isPlayingAudio;

    public TabState(Guid id, string? url, string title, DateTimeOffset now, string? faviconUrl = null,
                    bool isPinned = false, string? folder = null, bool isPrivate = false)
    {
        Id = id;
        IsPrivate = isPrivate;
        _url = url;
        _title = title;
        _faviconUrl = faviconUrl;
        _isPinned = isPinned;
        _folder = folder;
        _pinnedUrl = isPinned ? url : null;
        LastActive = now;
        SleptAt = now;
    }

    public static TabState FromRecord(TabRecord record, bool pinned, DateTimeOffset now)
    {
        var tab = new TabState(record.Id, record.Url, record.Title, now, record.FaviconUrl, pinned, record.Folder)
        {
            ScrollY = record.ScrollY ?? 0,
            Zoom = record.Zoom ?? 1,
            SavedInteractionState = record.InteractionState,
            LastActive = record.LastActive ?? now,
            CustomIcon = record.CustomIcon,
            CustomIconColor = record.CustomIconColor,
            CustomTitle = record.CustomTitle,
        };
        // Sessions saved before pinned URLs existed fall back to the page the tab was on (Tab.swift:88-89).
        if (pinned) tab.PinnedUrl = record.PinnedUrl ?? record.Url;
        return tab;
    }

    public Guid Id { get; }

    /// <summary>Never saved, recorded in history or the Archive, slept, or archived (Tab.swift:9-11).</summary>
    public bool IsPrivate { get; }

    public string? Url { get => _url; set { if (Set(ref _url, value)) NotifyDerived(); } }
    public string Title { get => _title; set { if (Set(ref _title, value)) NotifyDerived(); } }
    public string? FaviconUrl { get => _faviconUrl; set => Set(ref _faviconUrl, value); }

    /// <summary>Unpinning clears the pinned URL (Tab.swift:17-19).</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (!Set(ref _isPinned, value)) return;
            if (!value) PinnedUrl = null;
            NotifyDerived();
        }
    }

    /// <summary>Arc's pinned URL: where a pinned tab returns when reset or unloaded.</summary>
    public string? PinnedUrl { get => _pinnedUrl; set { if (Set(ref _pinnedUrl, value)) NotifyDerived(); } }
    public string? Folder { get => _folder; set => Set(ref _folder, value); }
    /// <summary>Emoji or SF Symbol name shown instead of the favicon.</summary>
    public string? CustomIcon { get => _customIcon; set => Set(ref _customIcon, value); }
    /// <summary>"#RRGGBB" tint when <see cref="CustomIcon"/> is a symbol.</summary>
    public string? CustomIconColor { get => _customIconColor; set => Set(ref _customIconColor, value); }
    public string? CustomTitle { get => _customTitle; set { if (Set(ref _customTitle, value)) NotifyDerived(); } }

    public bool IsLoading { get => _isLoading; set => Set(ref _isLoading, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    public bool CanGoBack { get => _canGoBack; set => Set(ref _canGoBack, value); }
    public bool CanGoForward { get => _canGoForward; set => Set(ref _canGoForward, value); }
    public double Zoom { get => _zoom; set => Set(ref _zoom, value); }
    public bool IsPlayingAudio { get => _isPlayingAudio; set => Set(ref _isPlayingAudio, value); }

    /// <summary>True while the platform layer holds a live web view for this tab.</summary>
    public bool IsAwake { get => _isAwake; internal set { if (Set(ref _isAwake, value)) OnPropertyChanged(nameof(IsAsleep)); } }
    public bool IsAsleep => !IsAwake;

    public double ScrollY { get; set; }
    public byte[]? SavedInteractionState { get; set; }
    public DateTimeOffset LastActive { get; set; }
    public DateTimeOffset? SleptAt { get; set; }
    public int ActiveDownloads { get; set; }

    /// <summary>
    /// Set while a pinned tab loads its pinned URL, so a server redirect (/ → /app/home) becomes
    /// the pinned URL instead of counting as navigating away (Tab.swift:57-59).
    /// </summary>
    public bool AdoptsRedirectedPinnedUrl { get; set; }

    /// <summary>A pinned tab that has navigated away from its pinned URL (Tab.swift:102-106).</summary>
    public bool HasLeftPinnedUrl =>
        IsPinned && PinnedUrl is not null && Url is not null && !UrlRules.SamePage(Url, PinnedUrl);

    /// <summary>Custom name, else page title, else host, else "New Tab" (Tab.swift:124-133).</summary>
    public string DisplayTitle => !string.IsNullOrEmpty(CustomTitle) ? CustomTitle : PageTitle;

    public string PageTitle
    {
        get
        {
            if (!string.IsNullOrEmpty(Title)) return Title;
            var host = UrlRules.Host(Url);
            return host.Length > 0 ? host : "New Tab";
        }
    }

    /// <summary>The persistent form (Tab.swift:93-109). <paramref name="liveUrl"/> and <paramref name="liveState"/> come from an awake web view.</summary>
    public TabRecord ToRecord(string? liveUrl = null, byte[]? liveState = null) => new()
    {
        Id = Id,
        Url = liveUrl ?? Url,
        Title = Title,
        FaviconUrl = FaviconUrl,
        Folder = Folder,
        ScrollY = ScrollY > 0 ? ScrollY : null,
        Zoom = Zoom == 1 ? null : Zoom,
        InteractionState = liveState ?? SavedInteractionState,
        LastActive = LastActive,
        CustomIcon = CustomIcon,
        CustomIconColor = CustomIconColor,
        PinnedUrl = IsPinned ? PinnedUrl : null,
        CustomTitle = CustomTitle,
    };

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(HasLeftPinnedUrl));
    }
}
