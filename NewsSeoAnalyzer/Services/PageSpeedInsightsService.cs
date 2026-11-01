using NewsSeoAnalyzer.Models;
using System.Globalization;
using System.Text.Json;

namespace NewsSeoAnalyzer.Services
{
    // Google PageSpeed Insights API'den Lighthouse kategorilerini ve web metriklerini alır.
    public sealed class PageSpeedInsightsService
    {
        private readonly HttpClient _httpClient;
        private readonly SeoAnalysisOptions _options;
        private readonly ILogger<PageSpeedInsightsService> _logger;

        public PageSpeedInsightsService(
            HttpClient httpClient,
            IConfiguration configuration,
            ILogger<PageSpeedInsightsService>? logger = null)
        {
            _httpClient = httpClient;
            _options = configuration.GetSection("SeoAnalysis").Get<SeoAnalysisOptions>() ?? new();
            _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<PageSpeedInsightsService>.Instance;
        }

        // Ayarlanan mobile/desktop stratejisiyle API çağrısı yapar ve sonucu sade modele çevirir.
        public async Task<PageSpeedAnalysisResult> AnalyzeAsync(string url, CancellationToken cancellationToken = default)
        {
            var result = new PageSpeedAnalysisResult();
            result.Recommendations.Add("── GOOGLE PAGESPEED / LIGHTHOUSE ANALİZİ ──");
            if (!_options.EnablePageSpeedInsights)
            {
                Add(result, SeoAnalysisStatus.Information, "PageSpeed Insights analizi yapılandırmadan kapatılmış.");
                return result;
            }

            var endpoint = "https://pagespeedonline.googleapis.com/pagespeedonline/v5/runPagespeed" +
                $"?url={Uri.EscapeDataString(url)}&strategy={Uri.EscapeDataString(_options.PageSpeedStrategy)}" +
                "&category=performance&category=accessibility&category=best-practices&category=seo";
            if (!string.IsNullOrWhiteSpace(_options.PageSpeedApiKey)) endpoint += $"&key={Uri.EscapeDataString(_options.PageSpeedApiKey)}";

            try
            {
                using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutSource.CancelAfter(TimeSpan.FromSeconds(30));
                using var response = await _httpClient.GetAsync(endpoint, timeoutSource.Token);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
                using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutSource.Token);
                var lighthouse = json.RootElement.GetProperty("lighthouseResult");
                var categories = lighthouse.GetProperty("categories");
                result.PerformanceScore = Score(categories, "performance");
                result.AccessibilityScore = Score(categories, "accessibility");
                result.BestPracticesScore = Score(categories, "best-practices");
                result.SeoScore = Score(categories, "seo");
                var audits = lighthouse.GetProperty("audits");
                result.LargestContentfulPaintMs = Numeric(audits, "largest-contentful-paint");
                result.CumulativeLayoutShift = Numeric(audits, "cumulative-layout-shift");
                result.TotalBlockingTimeMs = Numeric(audits, "total-blocking-time");
                result.IsAvailable = true;
                Add(result, result.PerformanceScore >= 90 ? SeoAnalysisStatus.Success : SeoAnalysisStatus.Warning,
                    $"Lighthouse mobil puanları: Performance {result.PerformanceScore}, Accessibility {result.AccessibilityScore}, Best Practices {result.BestPracticesScore}, SEO {result.SeoScore}.");
                AddMetric(result, "LCP", result.LargestContentfulPaintMs, 2500, "ms");
                AddMetric(result, "CLS", result.CumulativeLayoutShift, 0.1, "");
                AddMetric(result, "TBT (laboratuvar)", result.TotalBlockingTimeMs, 200, "ms");

                var opportunities = audits.EnumerateObject()
                    .Select(x => x.Value)
                    .Where(x => x.TryGetProperty("score", out var score) && score.ValueKind == JsonValueKind.Number && score.GetDouble() < 0.9 &&
                                x.TryGetProperty("title", out _))
                    .OrderBy(x => x.GetProperty("score").GetDouble()).Take(8);
                foreach (var audit in opportunities)
                    Add(result, SeoAnalysisStatus.Warning, "Lighthouse: " + audit.GetProperty("title").GetString());
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                Add(result, SeoAnalysisStatus.Information,
                    "PageSpeed Insights 30 saniye içinde yanıt vermedi; diğer analizler tamamlandı.");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "{Url} için PageSpeed Insights sonucu alınamadı.", url);
                Add(result, SeoAnalysisStatus.Information,
                    "PageSpeed Insights sonucu alınamadı; diğer analizler tamamlandı.");
            }
            return result;
        }

        private static int? Score(JsonElement categories, string name) =>
            categories.TryGetProperty(name, out var category) && category.TryGetProperty("score", out var score) && score.ValueKind == JsonValueKind.Number
                ? (int)Math.Round(score.GetDouble() * 100) : null;
        private static double? Numeric(JsonElement audits, string name) =>
            audits.TryGetProperty(name, out var audit) && audit.TryGetProperty("numericValue", out var value) && value.ValueKind == JsonValueKind.Number
                ? value.GetDouble() : null;
        private static void AddMetric(PageSpeedAnalysisResult result, string name, double? value, double good, string unit)
        {
            if (!value.HasValue) return;
            Add(result, value <= good ? SeoAnalysisStatus.Success : SeoAnalysisStatus.Warning,
                $"{name}: {value.Value.ToString("0.##", CultureInfo.InvariantCulture)} {unit} (iyi eşik: ≤ {good.ToString(CultureInfo.InvariantCulture)} {unit}).");
        }
        private static void Add(PageSpeedAnalysisResult result, SeoAnalysisStatus status, string message) =>
            result.Recommendations.Add(new SeoAnalysisItem { Status = status, Message = message }.ToStorageString());
    }
}
