using System.Text;

namespace Wren.Core.Rules;

/// <summary>Search engines (Support/SearchEngine.swift). Raw values match the Mac's "searchEngine" setting.</summary>
public enum SearchEngine
{
    Google,
    DuckDuckGo,
    Bing,
    Ecosia,
}

public static class SearchEngines
{
    public static SearchEngine Parse(string? raw) => raw switch
    {
        "duckDuckGo" => SearchEngine.DuckDuckGo,
        "bing" => SearchEngine.Bing,
        "ecosia" => SearchEngine.Ecosia,
        _ => SearchEngine.Google,
    };

    public static string RawValue(this SearchEngine engine) => engine switch
    {
        SearchEngine.DuckDuckGo => "duckDuckGo",
        SearchEngine.Bing => "bing",
        SearchEngine.Ecosia => "ecosia",
        _ => "google",
    };

    public static string Name(this SearchEngine engine) => engine switch
    {
        SearchEngine.DuckDuckGo => "DuckDuckGo",
        SearchEngine.Bing => "Bing",
        SearchEngine.Ecosia => "Ecosia",
        _ => "Google",
    };

    /// <summary>The search URL. The query is percent-encoded with &amp;+=?# also escaped (SearchEngine.swift:28-39).</summary>
    public static string SearchUrl(this SearchEngine engine, string query)
    {
        var baseUrl = engine switch
        {
            SearchEngine.DuckDuckGo => "https://duckduckgo.com/?q=",
            SearchEngine.Bing => "https://www.bing.com/search?q=",
            SearchEngine.Ecosia => "https://www.ecosia.org/search?q=",
            _ => "https://www.google.com/search?q=",
        };
        return baseUrl + EncodeQuery(query);
    }

    // Foundation's urlQueryAllowed minus "&+=?#": unreserved characters plus !$'()*,;:@/ stay as is.
    private static string EncodeQuery(string query)
    {
        const string allowed = "-._~!$'()*,;:@/";
        var sb = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(query))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || allowed.Contains(c, StringComparison.Ordinal))) sb.Append(c);
            else sb.Append('%').Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}

/// <summary>Turns what the user typed into a URL or a search (Support/URLParser.swift).</summary>
public static class AddressInput
{
    private static readonly HashSet<string> DirectSchemes = ["http", "https", "file", "about", "data"];

    /// <summary>A URL if the input looks like one, otherwise null (meaning: search).</summary>
    public static string? Url(string raw)
    {
        var input = raw.Trim();
        if (input.Length == 0) return null;

        var colon = input.IndexOf(':', StringComparison.Ordinal);
        if (colon > 0)
        {
            var scheme = input[..colon].ToLowerInvariant();
            if (DirectSchemes.Contains(scheme))
            {
                if (scheme is "http" or "https")
                {
                    return Uri.TryCreate(input, UriKind.Absolute, out var web) && web.Host.Length > 0 ? input : null;
                }
                return input;
            }
        }

        if (input.Contains(' ', StringComparison.Ordinal)) return null;
        if (!Uri.TryCreate("https://" + input, UriKind.Absolute, out var candidate) || candidate.Host.Length == 0) return null;
        var host = candidate.Host;
        if (host == "localhost" || IsIPv4(host)) return "http://" + input;
        var labels = host.Split('.');
        if (labels.Length < 2) return null;
        var tld = labels[^1];
        if (tld.Length < 2) return null;
        if (!tld.All(char.IsLetter) && !tld.StartsWith("xn--", StringComparison.Ordinal)) return null;
        return "https://" + input;
    }

    public static string Destination(string input, SearchEngine engine) =>
        Url(input) ?? engine.SearchUrl(input.Trim());

    /// <summary>Rough registrable domain ("mail.google.com" → "google.com", "bbc.co.uk" stays), used for Peek.</summary>
    public static string? SiteKey(string? host)
    {
        if (string.IsNullOrEmpty(host)) return null;
        host = host.ToLowerInvariant();
        if (IsIPv4(host)) return host;
        var labels = host.Split('.');
        if (labels.Length <= 2) return host;
        var tld = labels[^1];
        var second = labels[^2];
        var count = tld.Length == 2 && second.Length <= 3 ? 3 : 2;
        return string.Join('.', labels[^count..]);
    }

    public static bool IsSameSite(string? a, string? b)
    {
        var left = SiteKey(UrlRules.TryParse(a)?.Host);
        var right = SiteKey(UrlRules.TryParse(b)?.Host);
        return left is not null && right is not null && left == right;
    }

    private static bool IsIPv4(string host)
    {
        var parts = host.Split('.');
        return parts.Length == 4 && parts.All(p => int.TryParse(p, out var n) && n is >= 0 and <= 255 && p.Length > 0);
    }
}
