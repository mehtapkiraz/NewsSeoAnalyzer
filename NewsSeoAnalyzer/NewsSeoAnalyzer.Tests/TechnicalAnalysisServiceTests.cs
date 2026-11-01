using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Teknik HTML, görsel, başlık, mobil ve erişilebilirlik kontrollerini doğrular.
public class TechnicalAnalysisServiceTests
{
    [Fact]
    public void AnalyzeHtml_HealthyDocument_AwardsMostTechnicalPoints()
    {
        var html = """
            <html lang="tr"><head><script src="/app.js" defer></script><link rel="stylesheet" href="/app.css"></head>
            <body><main><h1>Haber başlığı</h1><h2>Detay</h2>
            <img src="hero.jpg" alt="Haber görseli" width="1200" height="675">
            <p>Bu haber metni ilk HTML yanıtında arama motorları ve kullanıcılar tarafından doğrudan okunabilecek kadar uzun biçimde bulunmaktadır. Teknik analiz bu metni JavaScript bağımlılığı olmadan görebilmelidir.</p>
            </main></body></html>
            """;

        var result = new TechnicalAnalysisService().AnalyzeHtml("https://example.com/haber", html);

        Assert.True(result.Score >= 13);
        Assert.Contains(result.Recommendations, x => x.Contains("tek bir ana H1"));
    }

    [Fact]
    public void AnalyzeHtml_ProblematicDocument_ReportsBlockingAndLayoutRisks()
    {
        var html = """
            <html><head><script src="http://cdn.example.com/app.js"></script></head>
            <body><h1>Bir</h1><h1>İki</h1><img src="http://cdn.example.com/a.jpg" loading="lazy"></body></html>
            """;

        var result = new TechnicalAnalysisService().AnalyzeHtml("https://example.com/haber", html);

        Assert.Contains(result.Recommendations, x => x.Contains("render-blocking"));
        Assert.Contains(result.Recommendations, x => x.Contains("mixed content"));
        Assert.Contains(result.Recommendations, x => x.Contains("width/height"));
    }
}
