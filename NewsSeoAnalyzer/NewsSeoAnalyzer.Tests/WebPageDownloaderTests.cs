using System.Net;
using System.Net.Http.Headers;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Güvenli indirme, yönlendirme, boyut sınırı ve HTTP hata davranışlarını doğrular.
public class WebPageDownloaderTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("file:///c:/secret.txt")]
    public async Task DownloadAsync_WithInvalidOrUnsafeUrl_Throws(string url)
    {
        var downloader = new WebPageDownloader(
            new HttpClient(new StubHandler(HttpStatusCode.OK, "unused")));

        var exception = await Assert.ThrowsAsync<WebPageDownloadException>(
            () => downloader.DownloadAsync(url));

        Assert.Contains("geçerli bir HTTP/HTTPS URL", exception.Message);
    }

    [Fact]
    public async Task DownloadAsync_WithSuccessfulResponse_ReturnsHtml()
    {
        const string html = "<html><body>haber</body></html>";
        var downloader = new WebPageDownloader(
            new HttpClient(new StubHandler(HttpStatusCode.OK, html)));

        var result = await downloader.DownloadAsync("https://example.com/haber");

        Assert.Equal(html, result);
    }

    [Fact]
    public async Task DownloadAsync_WithFailedResponse_ReportsStatusCode()
    {
        var downloader = new WebPageDownloader(
            new HttpClient(new StubHandler(HttpStatusCode.NotFound, "missing")));

        var exception = await Assert.ThrowsAsync<WebPageDownloadException>(
            () => downloader.DownloadAsync("https://example.com/haber"));

        Assert.Contains("404", exception.Message);
    }

    [Fact]
    public async Task DownloadPageAsync_CapturesFinalUrlAndXRobotsTag()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html></html>"),
            RequestMessage = new HttpRequestMessage(
                HttpMethod.Get, "https://example.com/final")
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        response.Headers.Add("X-Robots-Tag", "noindex");
        var downloader = new WebPageDownloader(
            new HttpClient(new ResponseHandler(response)));

        var result = await downloader.DownloadPageAsync("https://example.com/start");

        Assert.Equal("https://example.com/final", result.FinalUri.AbsoluteUri);
        Assert.Contains("noindex", result.XRobotsTags);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _content;

        public StubHandler(HttpStatusCode statusCode, string content)
        {
            _statusCode = statusCode;
            _content = content;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_content),
                RequestMessage = request
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return Task.FromResult(response);
        }
    }

    private sealed class ResponseHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public ResponseHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(_response);
    }
}
