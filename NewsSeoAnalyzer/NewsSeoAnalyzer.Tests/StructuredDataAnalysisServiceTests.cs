using NewsSeoAnalyzer.Services;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Tests;

// NewsArticle JSON-LD alanlarının bulunmasını, aday seçimini ve önerileri doğrular.
public class StructuredDataAnalysisServiceTests
{
    private readonly StructuredDataAnalysisService _service = new(new HttpClient());

    [Fact]
    public void AnalyzeHtml_WithNewsArticleInGraph_DetectsArticleAndCoreProperties()
    {
        const string url = "https://example.com/haber/test-haberi";
        const string title = "Test haberi için açıklayıcı başlık";
        const string description = "Test haberinin yapılandırılmış veri açıklaması.";
        var html = $$"""
            <html><head><script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@graph": [{
                "@type": "NewsArticle",
                "headline": "{{title}}",
                "description": "{{description}}",
                "image": { "@type": "ImageObject", "url": "https://example.com/image.jpg" },
                "datePublished": "2026-08-05T10:00:00+03:00",
                "dateModified": "2026-08-05T11:00:00+03:00",
                "author": { "@type": "Person", "name": "Test Yazar" },
                "publisher": {
                  "@type": "Organization",
                  "name": "Test Yayıncı",
                  "logo": { "@type": "ImageObject", "url": "https://example.com/logo.png" }
                },
                "mainEntityOfPage": { "@type": "WebPage", "@id": "{{url}}" }
              }]
            }
            </script></head><body></body></html>
            """;

        var result = _service.AnalyzeHtml(
            url, html, title, description, "https://example.com/image.jpg",
            new DateTime(2026, 8, 5, 10, 0, 0));

        Assert.True(result.HasJsonLd);
        Assert.True(result.HasValidJsonLd);
        Assert.True(result.HasArticleSchema);
        Assert.Equal(1, result.ArticleSchemaCount);
        Assert.Contains("NewsArticle", result.DetectedTypes);
        Assert.InRange(result.Score, 1, result.MaximumScore);
        Assert.Contains(result.Recommendations,
            item => SeoAnalysisItem.FromStorageString(item).Status == SeoAnalysisStatus.Success);
        Assert.DoesNotContain(result.Recommendations,
            item => item.Contains("@context") &&
                    SeoAnalysisItem.FromStorageString(item).Status == SeoAnalysisStatus.Error);
    }

    [Fact]
    public void AnalyzeHtml_WithInvalidJsonLd_ReportsInvalidStateWithoutArticle()
    {
        const string html = """
            <html><head>
              <script type="application/ld+json">{ "@type": "NewsArticle", invalid }</script>
            </head><body></body></html>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber/test", html, null, null, null, null);

        Assert.True(result.HasJsonLd);
        Assert.False(result.HasValidJsonLd);
        Assert.False(result.HasArticleSchema);
        Assert.Contains(result.Recommendations, x =>
            x.Contains("geçersizdir") &&
            SeoAnalysisItem.FromStorageString(x).Status == SeoAnalysisStatus.Error);
    }

    [Fact]
    public void AnalyzeHtml_WithoutJsonLd_ReturnsExplicitMissingState()
    {
        var result = _service.AnalyzeHtml(
            "https://example.com/haber/test",
            "<html><head></head><body></body></html>",
            null, null, null, null);

        Assert.False(result.HasJsonLd);
        Assert.False(result.HasValidJsonLd);
        Assert.False(result.HasArticleSchema);
        Assert.Equal(0, result.Score);
        Assert.Contains(result.Recommendations, x =>
            SeoAnalysisItem.FromStorageString(x).Status == SeoAnalysisStatus.Error);
    }

    [Fact]
    public void AnalyzeHtml_WithSchemaUrlBlogPosting_DetectsSupportedArticleType()
    {
        const string html = """
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@type": "https://schema.org/BlogPosting",
              "headline": "Örnek blog haberi başlığı"
            }
            </script>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber", html, null, null, null, null);

        Assert.True(result.HasArticleSchema);
        Assert.Contains("BlogPosting", result.DetectedTypes);
    }

    [Fact]
    public void AnalyzeHtml_SelectsArticleMatchingPageInsteadOfFirstArticle()
    {
        const string html = """
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@graph": [
                { "@type": "NewsArticle", "headline": "Başka haber", "mainEntityOfPage": "https://example.com/baska" },
                { "@type": "NewsArticle", "headline": "Doğru haber", "mainEntityOfPage": "https://example.com/dogru" }
              ]
            }
            </script>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/dogru", html, "Doğru haber", null, null, null);

        Assert.Contains(result.Recommendations, item =>
            item.Contains("mainEntityOfPage değeri haber URL adresiyle uyumludur"));
    }
}
