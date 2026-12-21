using Wren.Core.Rules;
using Wren.Core.State;

namespace Wren.Core.Tests;

public class UrlRulesTests
{
    [Theory]
    [InlineData("https://www.Example.com/a/", "http://example.com/a#frag", true)]
    [InlineData("https://example.com/a?x=1", "https://example.com/a?x=2", false)]
    [InlineData("https://example.com/a", "https://example.com/b", false)]
    public void SamePage(string a, string b, bool expected) => Assert.Equal(expected, UrlRules.SamePage(a, b));

    [Theory]
    // Scheme, www, case, default port, trailing slash, fragment and query order are ignored.
    [InlineData("https://www.docs.example.com/", "http://DOCS.example.com:80/#x", true)]
    [InlineData("https://example.com/p?a=1&b=2", "https://example.com/p?b=2&a=1", true)]
    // A favorite without a query matches the page with any query; one with a query needs the same.
    [InlineData("https://example.com/p", "https://example.com/p?utm_source=x", true)]
    [InlineData("https://example.com/p?hl=en", "https://example.com/p", false)]
    [InlineData("https://example.com:8443/", "https://example.com/", false)]
    [InlineData("https://example.com/a", "https://example.com/b", false)]
    public void FavoriteMatches(string favorite, string page, bool expected) =>
        Assert.Equal(expected, FavoriteMatch.Matches(favorite, page));

    [Fact]
    public void PageKeyDropsOnlyTheFragment()
    {
        Assert.Equal("https://a.example/x?y=1", UrlRules.PageKey("https://a.example/x?y=1#z"));
        Assert.Null(UrlRules.PageKey(null));
    }

    [Theory]
    [InlineData("https://a.example/", true)]
    [InlineData("about:blank", false)]
    [InlineData(null, false)]
    public void Archivable(string? url, bool expected) => Assert.Equal(expected, UrlRules.IsArchivable(url));

    [Theory]
    [InlineData("star.fill", true)]
    [InlineData("🔥", false)]
    [InlineData("", false)]
    public void IconKinds(string icon, bool symbol) => Assert.Equal(symbol, Icons.IsSymbol(icon));
}
