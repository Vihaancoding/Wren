namespace ArcXWin.Services;

/// <summary>Port of the macOS URLParser: decides whether typed text is a web address or a search.</summary>
public static class UrlParser
{
    private static readonly HashSet<string> DirectSchemes = new() { "http", "https", "file", "about", "data" };

    /// <summary>The URL if the input looks like one, otherwise null (meaning: search).</summary>
    public static string? FromInput(string raw)
    {
        var input = raw.Trim();
        if (input.Length == 0) return null;

        if (Uri.TryCreate(input, UriKind.Absolute, out var abs) && DirectSchemes.Contains(abs.Scheme))
        {
            if (abs.Scheme is "http" or "https") return abs.Host.Length > 0 ? abs.ToString() : null;
            return abs.ToString();
        }
        if (input.Contains(' ')) return null;

        if (!Uri.TryCreate("https://" + input, UriKind.Absolute, out var candidate) || candidate.Host.Length == 0) return null;
        var host = candidate.Host;
        if (host == "localhost" || IsIPv4(host)) return "http://" + input;
        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length < 2) return null;
        var tld = labels[^1];
        if (tld.Length < 2) return null;
        if (!tld.All(char.IsLetter) && !tld.StartsWith("xn--", StringComparison.Ordinal)) return null;
        return candidate.ToString();
    }

    public static string SearchUrl(string query)
    {
        var q = Uri.EscapeDataString(query);
        return AppSettings.Current.Engine switch
        {
            Services.SearchEngine.DuckDuckGo => "https://duckduckgo.com/?q=" + q,
            Services.SearchEngine.Bing => "https://www.bing.com/search?q=" + q,
            Services.SearchEngine.Ecosia => "https://www.ecosia.org/search?q=" + q,
            _ => "https://www.google.com/search?q=" + q,
        };
    }

    public static string Destination(string input) => FromInput(input) ?? SearchUrl(input.Trim());

    public static string EngineName => AppSettings.Current.Engine.ToString();

    /// <summary>Rough registrable domain ("mail.google.com" -> "google.com", "bbc.co.uk" stays).</summary>
    public static string SiteKey(string host)
    {
        host = host.ToLowerInvariant();
        if (host.Length == 0 || IsIPv4(host)) return host;
        var labels = host.Split('.');
        if (labels.Length <= 2) return host;
        var count = labels[^1].Length == 2 && labels[^2].Length <= 3 ? 3 : 2;
        return string.Join('.', labels.Skip(labels.Length - count));
    }

    private static bool IsIPv4(string host)
    {
        var parts = host.Split('.');
        return parts.Length == 4 && parts.All(p => int.TryParse(p, out var n) && n is >= 0 and <= 255);
    }
}
