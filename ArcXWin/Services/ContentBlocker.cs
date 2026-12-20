namespace ArcXWin.Services;

/// <summary>
/// Blocks third-party requests to common ad and tracker hosts (the same list the macOS app compiles
/// into a WKContentRuleList). Runs on WebView2's WebResourceRequested event for just these hosts.
/// </summary>
public static class ContentBlocker
{
    public static readonly string[] BlockedDomains =
    {
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "google-analytics.com",
        "googletagmanager.com", "googletagservices.com", "adservice.google.com", "pagead2.googlesyndication.com",
        "adnxs.com", "adsrvr.org", "advertising.com", "amazon-adsystem.com", "criteo.com", "criteo.net",
        "outbrain.com", "taboola.com", "scorecardresearch.com", "quantserve.com", "quantcount.com",
        "moatads.com", "pubmatic.com", "rubiconproject.com", "openx.net", "casalemedia.com", "bidswitch.net",
        "smartadserver.com", "yieldmo.com", "adform.net", "media.net", "hotjar.com", "mouseflow.com",
        "crazyegg.com", "fullstory.com", "chartbeat.com", "chartbeat.net", "mixpanel.com", "segment.io",
        "ads-twitter.com", "static.ads-twitter.com", "analytics.twitter.com", "bat.bing.com", "clarity.ms",
        "adroll.com", "zedo.com", "teads.tv", "33across.com", "sharethrough.com", "indexww.com", "lijit.com",
        "sovrn.com", "contextweb.com", "serving-sys.com", "doubleverify.com", "adsafeprotected.com",
        "imrworldwide.com", "krxd.net", "bluekai.com", "demdex.net", "everesttech.net", "rlcdn.com",
        "tapad.com", "agkn.com", "mathtag.com", "turn.com", "exelator.com", "spotxchange.com",
        "yieldlab.net", "adition.com", "smaato.net", "inmobi.com", "mgid.com", "revcontent.com",
        "propellerads.com", "popads.net", "adcolony.com", "unityads.unity3d.com", "app-measurement.com"
    };

    /// <summary>WebView2 URL filter patterns, two per domain (the domain itself and its subdomains).</summary>
    public static IEnumerable<string> FilterPatterns() =>
        BlockedDomains.SelectMany(d => new[] { $"*://{d}/*", $"*://*.{d}/*" });

    public static bool ShouldBlock(string requestHost, string pageHost)
    {
        var s = AppSettings.Current;
        if (!s.ContentBlocking || requestHost.Length == 0) return false;
        if (UrlParser.SiteKey(requestHost) == UrlParser.SiteKey(pageHost)) return false;   // third-party only
        if (s.AllowedAdSites.Any(a => Matches(pageHost, a))) return false;
        return BlockedDomains.Any(d => Matches(requestHost, d));
    }

    public static bool Matches(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
}
