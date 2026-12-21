namespace Wren.Core.Rules;

/// <summary>URL comparisons used across the app, ported from the Mac sources named on each member.</summary>
public static class UrlRules
{
    public static Uri? TryParse(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null;

    /// <summary>Host without "www.", lower-cased (Support/SiteZoom.swift:6-10).</summary>
    public static string? SiteHost(string? url)
    {
        var uri = TryParse(url);
        if (uri is null || string.IsNullOrEmpty(uri.Host)) return null;
        var host = uri.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>Host as written (lower-cased by Uri), used by Tidy grouping and default tab titles.</summary>
    public static string Host(string? url) => TryParse(url)?.Host ?? "";

    /// <summary>
    /// Same page, ignoring the fragment, trailing slashes, host case, "www." and http→https
    /// (Models/Tab.swift:109-122).
    /// </summary>
    public static bool SamePage(string a, string b)
    {
        static string Key(string url)
        {
            var uri = TryParse(url);
            if (uri is null) return url;
            var scheme = uri.Scheme.ToLowerInvariant();
            if (scheme == "https") scheme = "http";
            var path = uri.AbsolutePath.TrimEnd('/');
            var query = uri.Query; // includes '?' when present
            return $"{scheme}://{SiteHost(url)}{path}{query}";
        }
        return Key(a) == Key(b);
    }

    /// <summary>A page's identity for duplicate detection: the URL without its fragment (BrowserState.swift:1696-1701).</summary>
    public static string? PageKey(string? url)
    {
        if (url is null) return null;
        var hash = url.IndexOf('#', StringComparison.Ordinal);
        return hash >= 0 ? url[..hash] : url;
    }

    /// <summary>True for about: pages and tabs without a URL, which are never archived (BrowserState.swift:1596-1597).</summary>
    public static bool IsArchivable(string? url)
    {
        var uri = TryParse(url);
        return uri is not null && !string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsWeb(string? url)
    {
        var scheme = TryParse(url)?.Scheme;
        return scheme is "http" or "https";
    }
}

/// <summary>
/// Whether a page is "the same place" as a favorite (Support/FavoriteMatch.swift): scheme,
/// "www.", host case, default ports, trailing slash, fragment and query order are ignored. A
/// favorite without a query matches the page with any query; one with a query needs the same.
/// </summary>
public static class FavoriteMatch
{
    public static bool Matches(string favorite, string? page)
    {
        if (page is null) return false;
        var a = Key.From(favorite);
        var b = Key.From(page);
        if (a is null || b is null) return StripFragment(favorite) == StripFragment(page);
        if (a.Host != b.Host || a.Port != b.Port || a.Path != b.Path) return false;
        return a.Query.Count == 0 || a.Query.SequenceEqual(b.Query);
    }

    private sealed record Key(string Host, int? Port, string Path, IReadOnlyList<string> Query)
    {
        public static Key? From(string url)
        {
            var uri = UrlRules.TryParse(url);
            if (uri is null || string.IsNullOrEmpty(uri.Host)) return null;
            var host = uri.Host.ToLowerInvariant();
            if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
            host = host.TrimEnd('.');
            // Uri reports the scheme's default port when none is written; both count as "no port".
            int? port = uri.IsDefaultPort ? null : uri.Port;
            var path = uri.AbsolutePath.TrimEnd('/');
            var query = uri.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Contains('=', StringComparison.Ordinal) ? p : p + "=")
                .Order(StringComparer.Ordinal)
                .ToList();
            return new Key(host, port, path, query);
        }
    }

    private static string StripFragment(string url) => UrlRules.PageKey(url) ?? url;
}
