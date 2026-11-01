using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// RSS ayrıştırma, haber kaydetme ve tekrar URL önleme akışını veritabanıyla birlikte sınar.
public class RssServiceIntegrationTests
{
    [Fact]
    public async Task ValidateFeedUrlAsync_WhenContentIsNormalHtml_RejectsSource()
    {
        const string html = "<html><head><title>Sabah</title></head><body>Site ana sayfası</body></html>";
        await using var context = CreateContext();
        var service = CreateService(context, html, "text/html");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ValidateFeedUrlAsync("https://www.sabah.com.tr/"));

        Assert.Contains("RSS/Atom", exception.Message);
    }

    [Fact]
    public async Task ValidateFeedUrlAsync_WhenContentIsRss_AcceptsSource()
    {
        const string rss = """
            <rss version="2.0"><channel><title>Test</title>
              <item><title>Haber</title><link>https://example.com/haber</link></item>
            </channel></rss>
            """;
        await using var context = CreateContext();
        var service = CreateService(context, rss, "application/rss+xml");

        await service.ValidateFeedUrlAsync("https://example.com/rss");
    }

    [Fact]
    public async Task ValidateFeedUrlAsync_WhenContentIsAtom_AcceptsSource()
    {
        const string atom = """
            <feed xmlns="http://www.w3.org/2005/Atom">
              <title>Test</title><entry><title>Haber</title>
              <link href="https://example.com/haber" /></entry>
            </feed>
            """;
        await using var context = CreateContext();
        var service = CreateService(context, atom, "application/atom+xml");

        await service.ValidateFeedUrlAsync("https://example.com/feed");
    }

    [Fact]
    public async Task FetchAndSaveNewsAsync_WhenRunTwice_DoesNotSaveOrFetchArticleTwice()
    {
        const string rss = """
            <rss version="2.0"><channel>
              <item>
                <title>Tekil test haberi</title>
                <link>https://example.com/haber/test/?utm_source=rss</link>
                <description>Test açıklaması</description>
                <enclosure url="https://example.com/image.jpg" type="image/jpeg" />
              </item>
            </channel></rss>
            """;
        await using var context = CreateContext();
        var source = new RssSource
        {
            Name = "Test",
            Url = "https://example.com/rss",
            IsActive = true
        };
        context.RssSources.Add(source);
        await context.SaveChangesAsync();

        var handler = new CountingRssHandler(rss);
        var service = new RssService(
            context, new HttpClient(handler), new AllowAllExternalUrlValidator());

        var firstCount = await service.FetchAndSaveNewsAsync(source.Id);
        var secondCount = await service.FetchAndSaveNewsAsync(source.Id);

        Assert.Equal(1, firstCount);
        Assert.Equal(0, secondCount);
        Assert.Equal(1, await context.News.CountAsync());
        Assert.Equal("https://example.com/haber/test",
            await context.News.Select(news => news.NormalizedUrl).SingleAsync());
        Assert.Equal(2, handler.RequestCount);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static RssService CreateService(
        ApplicationDbContext context,
        string content,
        string mediaType)
    {
        return new RssService(
            context,
            new HttpClient(new CountingRssHandler(content, mediaType)),
            new AllowAllExternalUrlValidator());
    }

    private sealed class CountingRssHandler : HttpMessageHandler
    {
        private readonly string _rss;
        public int RequestCount { get; private set; }

        private readonly string _mediaType;

        public CountingRssHandler(string rss, string mediaType = "application/rss+xml")
        {
            _rss = rss;
            _mediaType = mediaType;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_rss),
                RequestMessage = request
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(_mediaType);
            return Task.FromResult(response);
        }
    }
}
