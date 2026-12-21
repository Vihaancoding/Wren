using Wren.Core.Rules;

namespace Wren.Core.Tests;

public class AddressInputTests
{
    [Theory]
    [InlineData("example.com", "https://example.com")]
    [InlineData("  example.com/path?q=1  ", "https://example.com/path?q=1")]
    [InlineData("https://example.com", "https://example.com")]
    [InlineData("localhost:3000", "http://localhost:3000")]
    [InlineData("192.168.1.1", "http://192.168.1.1")]
    [InlineData("about:blank", "about:blank")]
    [InlineData("xn--bcher-kva.xn--tckwe", "https://xn--bcher-kva.xn--tckwe")]
    [InlineData("hello world", null)]
    [InlineData("hello", null)]
    [InlineData("version1.2", null)]
    [InlineData("https://", null)]
    public void UrlOrSearch(string input, string? expected) => Assert.Equal(expected, AddressInput.Url(input));

    [Fact]
    public void SearchEncodesLikeFoundation()
    {
        Assert.Equal("https://www.google.com/search?q=a%20b%26c%2B1%3Dd%3F%23", SearchEngine.Google.SearchUrl("a b&c+1=d?#"));
        Assert.Equal("https://duckduckgo.com/?q=caf%C3%A9", SearchEngine.DuckDuckGo.SearchUrl("café"));
        Assert.Equal("https://www.bing.com/search?q=hello", AddressInput.Destination(" hello ", SearchEngine.Bing));
    }

    [Theory]
    [InlineData("mail.google.com", "google.com")]
    [InlineData("news.bbc.co.uk", "bbc.co.uk")]
    [InlineData("example.com", "example.com")]
    public void SiteKeys(string host, string key) => Assert.Equal(key, AddressInput.SiteKey(host));

    [Fact]
    public void SameSite()
    {
        Assert.True(AddressInput.IsSameSite("https://mail.google.com/x", "https://docs.google.com/"));
        Assert.False(AddressInput.IsSameSite("https://a.example/", "https://b.example/"));
    }

    [Fact]
    public void EngineRawValuesMatchTheMac()
    {
        Assert.Equal(SearchEngine.DuckDuckGo, SearchEngines.Parse("duckDuckGo"));
        Assert.Equal(SearchEngine.Google, SearchEngines.Parse("unknown"));
        Assert.Equal("ecosia", SearchEngine.Ecosia.RawValue());
    }
}
