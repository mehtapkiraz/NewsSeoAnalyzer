using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Title, description, canonical, robots ve sosyal meta kontrollerinin beklenen puanlarını doğrular.
public class MetaAnalysisServiceTests
{
    private readonly MetaAnalysisService _service = new(new HttpClient());

    [Fact]
    public void AnalyzeHtml_WithCompleteMetadata_ReturnsExpectedFieldsAndBoundedScore()
    {
        const string url = "https://example.com/haber/test-haberi";
        const string title = "Test haberi için açıklayıcı ve özgün bir başlık";
        const string description = "Bu test haberi, meta açıklamasının arama sonuçlarında doğru ve açıklayıcı biçimde gösterilmesini doğrulamak için hazırlanmış yeterince uzun bir örnek metindir.";
        var html = $$"""
            <html><head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta name="robots" content="index,follow">
              <title>{{title}}</title>
              <meta name="description" content="{{description}}">
              <link rel="canonical" href="{{url}}">
              <meta property="og:title" content="{{title}}">
              <meta property="og:description" content="{{description}}">
              <meta property="og:url" content="{{url}}">
              <meta property="og:type" content="article">
              <meta property="og:image" content="https://example.com/image.jpg">
              <meta name="twitter:card" content="summary_large_image">
              <meta name="twitter:title" content="{{title}}">
              <meta name="twitter:description" content="{{description}}">
              <meta name="twitter:image" content="https://example.com/image.jpg">
            </head><body></body></html>
            """;

        var result = _service.AnalyzeHtml(url, html, title, description);

        Assert.Equal(title, result.PageTitle);
        Assert.Equal(description, result.MetaDescription);
        Assert.Equal(url, result.CanonicalUrl);
        Assert.InRange(result.Score, 1, result.MaximumScore);
        Assert.DoesNotContain(result.Recommendations, IsError);
    }

    [Fact]
    public void AnalyzeHtml_WithMissingCriticalMetadata_ReportsErrors()
    {
        var result = _service.AnalyzeHtml(
            "https://example.com/haber/eksik",
            "<html><head></head><body></body></html>",
            null,
            null);

        Assert.Null(result.PageTitle);
        Assert.Null(result.MetaDescription);
        Assert.Contains(result.Recommendations, IsError);
    }

    private static bool IsError(string item) =>
        SeoAnalysisItem.FromStorageString(item).Status == SeoAnalysisStatus.Error;

    [Fact]
    public void AnalyzeHtml_WithDifferentCanonicalQuery_DoesNotReportCanonicalAsMatching()
    {
        const string html = """
            <html><head>
              <title>Yeterince uzun örnek haber başlığı burada bulunuyor</title>
              <link rel="canonical" href="https://example.com/haber?id=20">
            </head></html>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber?id=10", html, null, null);

        Assert.Contains(result.Recommendations, item =>
            item.Contains("Canonical adresi haber URL adresinden farklıdır"));
    }

    [Fact]
    public void AnalyzeHtml_WithGooglebotNoIndex_DetectsRestrictiveCombinedRule()
    {
        const string html = """
            <html><head>
              <title>Yeterince uzun örnek haber başlığı burada bulunuyor</title>
              <meta name="robots" content="index,follow">
              <meta name="googlebot" content="noindex">
            </head></html>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber", html, null, null);

        Assert.Contains(result.Recommendations, item =>
            item.Contains("noindex") && IsError(item));
    }

    [Fact]
    public void AnalyzeHtml_WithoutOpenGraph_ReportsWarningInsteadOfError()
    {
        var result = _service.AnalyzeHtml(
            "https://example.com/haber",
            "<html><head><title>Yeterince uzun örnek haber başlığı burada bulunuyor</title></head></html>",
            null,
            null);

        Assert.DoesNotContain(result.Recommendations, item =>
            item.Contains("og:") && IsError(item));
    }

    [Fact]
    public void AnalyzeHtml_AllowsMultipleRobotsAndOpenGraphImages()
    {
        const string html = """
            <html><head>
              <title>Yeterince uzun örnek haber başlığı burada bulunuyor</title>
              <meta name="robots" content="index">
              <meta name="robots" content="follow">
              <meta property="og:image" content="https://example.com/one.jpg">
              <meta property="og:image" content="https://example.com/two.jpg">
            </head></html>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber", html, null, null);

        Assert.DoesNotContain(result.Recommendations, item =>
            item.Contains("name:robots etiketi 2 kez") ||
            item.Contains("og:image etiketi 2 kez"));
    }

    [Fact]
    public void AnalyzeHtml_RecognizesCanonicalInRelTokenList()
    {
        const string html = """
            <html><head>
              <title>Yeterince uzun örnek haber başlığı burada bulunuyor</title>
              <link rel="alternate canonical" href="https://example.com/haber">
            </head></html>
            """;

        var result = _service.AnalyzeHtml(
            "https://example.com/haber", html, null, null);

        Assert.Equal("https://example.com/haber", result.CanonicalUrl);
    }
}
