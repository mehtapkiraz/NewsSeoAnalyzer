using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// SEO analiz kategorilerinin birlikte çalışmasını ve sonuçların kaydedilmesini doğrular.
public class SeoAnalysisServiceIntegrationTests
{
    [Fact]
    public async Task AnalyzeNewsAsync_WhenRepeated_UpdatesCurrentCategoryScores()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new ApplicationDbContext(options);
        var source = new RssSource
        {
            Name = "Test",
            Url = "https://example.com/rss",
            IsActive = true
        };
        var news = new News
        {
            Title = "Test haberi için yeterince açıklayıcı ve özgün başlık",
            Description = string.Join(' ', Enumerable.Repeat("açıklayıcı haber metni", 12)),
            Url = "https://example.com/haber",
            NormalizedUrl = "https://example.com/haber",
            ImageUrl = "https://example.com/image.jpg",
            RssSource = source
        };
        context.News.Add(news);
        await context.SaveChangesAsync();

        var html = CreateArticleHtml(news.Title, news.Description);
        var client = new HttpClient(new HtmlHandler(html));
        var service = new SeoAnalysisService(
            context,
            new MetaAnalysisService(client),
            new StructuredDataAnalysisService(client),
            new SingleClientFactory(client),
            new ConfigurationBuilder().Build());

        await service.AnalyzeNewsAsync(news.Id);
        await service.AnalyzeNewsAsync(news.Id);

        Assert.NotNull(news.ContentSeoScore);
        Assert.NotNull(news.MetaSeoScore);
        Assert.NotNull(news.StructuredDataSeoScore);
        Assert.NotNull(news.TechnicalSeoScore);
        Assert.Equal(news.SeoScore,
            news.ContentSeoScore + news.MetaSeoScore +
            news.StructuredDataSeoScore + news.TechnicalSeoScore);
    }

    private static string CreateArticleHtml(string title, string description)
    {
        var paragraphs = string.Join(string.Empty,
            Enumerable.Range(1, 8).Select(index =>
                $"<p>{string.Join(' ', Enumerable.Repeat($"haber içerik kelimesi {index}", 45))}</p>"));

        return $$"""
            <html><head>
              <meta charset="utf-8"><meta name="viewport" content="width=device-width">
              <title>{{title}}</title><meta name="description" content="{{description}}">
              <link rel="canonical" href="https://example.com/haber">
              <script type="application/ld+json">
              { "@context":"https://schema.org", "@type":"NewsArticle",
                "headline":"{{title}}", "description":"{{description}}",
                "image":"https://example.com/image.jpg",
                "datePublished":"2026-08-06T10:00:00+03:00",
                "author":{ "@type":"Person", "name":"Test Yazar", "url":"https://example.com/yazar" },
                "publisher":{ "@type":"Organization", "name":"Test Yayıncı" },
                "mainEntityOfPage":"https://example.com/haber" }
              </script>
            </head><body><article><h2>Alt başlık</h2><h3>İkinci başlık</h3>{{paragraphs}}</article></body></html>
            """;
    }

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public SingleClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class HtmlHandler : HttpMessageHandler
    {
        private readonly string _html;
        public HtmlHandler(string html) => _html = html;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_html),
                RequestMessage = request
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return Task.FromResult(response);
        }
    }
}
