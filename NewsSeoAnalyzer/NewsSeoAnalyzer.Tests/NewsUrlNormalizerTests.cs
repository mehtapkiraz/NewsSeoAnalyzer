using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Farklı görünen aynı haber URL'lerinin ortak standart adrese dönüştürüldüğünü doğrular.
public class NewsUrlNormalizerTests
{
    [Theory]
    [InlineData(
        "https://EXAMPLE.com/haber/test/?utm_source=rss#section",
        "https://example.com/haber/test")]
    [InlineData(
        "https://example.com/haber/test?b=2&utm_medium=feed&a=1",
        "https://example.com/haber/test?a=1&b=2")]
    [InlineData(
        "https://example.com:443/haber/test/",
        "https://example.com/haber/test")]
    public void Normalize_RemovesNonIdentityUrlDifferences(
        string input,
        string expected)
    {
        Assert.Equal(expected, NewsUrlNormalizer.Normalize(input));
    }

    [Fact]
    public void Normalize_PreservesMeaningfulQueryParameters()
    {
        const string url = "https://example.com/haber?id=42";

        Assert.Equal(url, NewsUrlNormalizer.Normalize(url));
    }
}
