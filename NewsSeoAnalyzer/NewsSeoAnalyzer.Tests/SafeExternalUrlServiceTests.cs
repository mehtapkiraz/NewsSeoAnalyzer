using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// SSRF korumasının özel IP, hatalı şema, port ve güvenli adres kararlarını sınar.
public class SafeExternalUrlServiceTests
{
    private readonly SafeExternalUrlService _service = new();

    [Theory]
    [InlineData("http://127.0.0.1/feed")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://10.0.0.5/rss")]
    [InlineData("http://192.168.1.2/rss")]
    [InlineData("http://[::1]/rss")]
    [InlineData("http://localhost/rss")]
    public async Task ValidateAsync_PrivateOrLocalAddress_IsRejected(string url)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ValidateAsync(url));
    }

    [Theory]
    [InlineData("ftp://example.com/rss")]
    [InlineData("http://user:password@example.com/rss")]
    [InlineData("https://example.com:8443/rss")]
    public async Task ValidateAsync_UnsafeUrlShape_IsRejected(string url)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ValidateAsync(url));
    }
}
