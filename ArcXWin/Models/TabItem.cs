using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ArcXWin.Models;

/// <summary>
/// A browser tab. <see cref="View"/> is null while the tab sleeps: a sleeping tab keeps only its
/// URL and title, so it costs no renderer process (same idea as the macOS app's sleeping tabs).
/// </summary>
public sealed class TabItem : INotifyPropertyChanged
{
    private string _title = "New Tab";
    private string _url = "";
    private bool _isPinned;
    private string? _customTitle;
    private string? _pinnedUrl;
    private string? _faviconUrl;
    private ImageSource? _favicon;
    private string? _folder;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ProfileId { get; set; }

    public string Title { get => _title; set { if (Set(ref _title, value)) OnChanged(nameof(DisplayTitle)); } }
    public string Url { get => _url; set { if (Set(ref _url, value)) OnChanged(nameof(DisplayTitle)); } }

    /// <summary>Name the user gave the tab; the page title keeps updating underneath it.</summary>
    public string? CustomTitle { get => _customTitle; set { if (Set(ref _customTitle, value)) OnChanged(nameof(DisplayTitle)); } }

    /// <summary>The page a pinned tab goes back to when it is reset.</summary>
    public string? PinnedUrl { get => _pinnedUrl; set { if (Set(ref _pinnedUrl, value)) OnChanged(nameof(DisplayTitle)); } }

    public bool IsPinned
    {
        get => _isPinned;
        set { if (Set(ref _isPinned, value)) { if (!value) { PinnedUrl = null; Folder = null; } OnChanged(nameof(DisplayTitle)); } }
    }

    /// <summary>Name of the pinned folder this tab sits in (pinned tabs only).</summary>
    public string? Folder { get => _folder; set { if (Set(ref _folder, string.IsNullOrWhiteSpace(value) ? null : value)) OnChanged(nameof(Indent)); } }

    public Thickness Indent => IsPinned && !string.IsNullOrEmpty(Folder) ? new Thickness(18, 0, 0, 0) : new Thickness(0);

    public string DisplayTitle
    {
        get
        {
            var t = string.IsNullOrWhiteSpace(CustomTitle) ? (string.IsNullOrWhiteSpace(Title) ? Url : Title) : CustomTitle!;
            // Like Arc: a "/" marks a pinned tab that has navigated away from its pinned page.
            return IsPinned && PinnedUrl is not null && !string.Equals(PinnedUrl, Url, StringComparison.OrdinalIgnoreCase) ? "/ " + t : t;
        }
    }

    public string? FaviconUrl
    {
        get => _faviconUrl;
        set
        {
            if (!Set(ref _faviconUrl, value)) return;
            _favicon = null;
            OnChanged(nameof(Favicon));
        }
    }

    public ImageSource? Favicon
    {
        get
        {
            if (_favicon is not null) return _favicon;
            var src = _faviconUrl;
            if (string.IsNullOrEmpty(src) && Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http"))
                src = u.GetLeftPart(UriPartial.Authority) + "/favicon.ico";
            if (string.IsNullOrEmpty(src) || !Uri.TryCreate(src, UriKind.Absolute, out var iconUri)) return null;
            try { return _favicon = new BitmapImage(iconUri); } catch (Exception) { return null; }
        }
    }

    public DateTime LastActive { get; set; } = DateTime.UtcNow;
    public WebView2? View { get; set; }
    public bool IsAwake => View is not null;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; OnChanged(n); return true;
    }
}
