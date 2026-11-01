using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Haber başlık, description ve içeriğini Gemini'ye göndererek SEO önerileri üretir.
    public class GeminiService
    {
        private readonly HttpClient _httpClient;
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ILogger<GeminiService> _logger;

        public GeminiService(
            HttpClient httpClient,
            ApplicationDbContext context,
            IConfiguration configuration,
            ILogger<GeminiService>? logger = null)
        {
            _httpClient = httpClient;
            _context = context;
            _configuration = configuration;
            _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<GeminiService>.Instance;
        }

        // Tek haber için prompt oluşturur, JSON cevabını ayrıştırır ve sonucu veritabanına kaydeder.
        public async Task AnalyzeNewsAsync(
            int newsId,
            CancellationToken cancellationToken = default)
        {
            var news = await _context.News
                .FirstOrDefaultAsync(x => x.Id == newsId, cancellationToken);

            if (news == null)
            {
                throw new Exception("Analiz edilecek haber bulunamadı.");
            }

            var apiKey = _configuration["Gemini:ApiKey"];

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new Exception(
                    "Gemini API anahtarı bulunamadı. User Secrets ayarlarını kontrol edin.");
            }

            var model = _configuration["Gemini:Model"];

            if (string.IsNullOrWhiteSpace(model))
            {
                model = "gemini-3.5-flash-lite";
            }

            var cleanContent = CleanHtml(news.Content);

            if (cleanContent.Length > 6000)
            {
                cleanContent = cleanContent[..6000];
            }

            var prompt = $$"""
    Aşağıdaki Türkçe haber metnini SEO açısından analiz et.

    Haber başlığı:
    {{news.Title}}

    Haber açıklaması:
    {{news.Description ?? "Açıklama bulunmuyor."}}

    Haber içeriği:
    {{cleanContent}}

    Haber URL adresi:
    {{news.Url}}

    Yalnızca geçerli JSON formatında cevap ver.
    Markdown kod bloğu kullanma.
    JSON dışında hiçbir açıklama yazma.

    Şu yapıyı kullan:

    {
      "suggestedTitle": "SEO uyumlu önerilen haber başlığı",
      "metaDescription": "En fazla 160 karakterlik meta açıklaması",
      "keywords": "virgülle ayrılmış anahtar kelimeler",
      "evaluation": "Haberin SEO açısından genel değerlendirmesi",
      "recommendations": "Editör için uygulanabilir geliştirme önerileri"
    }
    """;
            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new
                            {
                                text = prompt
                            }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.4,
                    maxOutputTokens = 1500,
                    responseMimeType = "application/json"
                }
            };

            var requestUrl =
                $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                requestUrl);

            request.Headers.Add("x-goog-api-key", apiKey);
            request.Content = JsonContent.Create(requestBody);

            using var response =
                await SendWithTimeoutAsync(request, cancellationToken);

            var responseContent =
                await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(
                    $"Gemini API hatası ({(int)response.StatusCode}): {responseContent}");
            }

            using var responseDocument =
                JsonDocument.Parse(responseContent);

            var root = responseDocument.RootElement;

            if (!root.TryGetProperty("candidates", out var candidates) ||
                candidates.GetArrayLength() == 0)
            {
                throw new Exception(
                    "Gemini API geçerli bir analiz sonucu döndürmedi.");
            }

            var resultText = candidates[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(resultText))
            {
                throw new Exception(
                    "Gemini tarafından boş bir analiz sonucu döndürüldü.");
            }

            resultText = CleanJsonText(resultText);

            var aiResult = JsonSerializer.Deserialize<GeminiAnalysisResult>(
                resultText,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

            if (aiResult == null)
            {
                throw new Exception(
                    "Gemini analiz sonucu okunamadı.");
            }

            news.AiSuggestedTitle =
                LimitText(aiResult.SuggestedTitle, 300);

            news.AiMetaDescription =
                LimitText(aiResult.MetaDescription, 1000);

            news.AiKeywords =
                aiResult.Keywords;

            news.AiEvaluation =
                aiResult.Evaluation;

            news.AiRecommendations =
                aiResult.Recommendations;

            news.AiAnalyzedDate =
                DateTime.Now;

            await _context.SaveChangesAsync(cancellationToken);
        }

        // Uzun süren AI isteğini belirtilen sürede iptal ederek kaynakların kilitlenmesini önler.
        private async Task<HttpResponseMessage> SendWithTimeoutAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(TimeSpan.FromSeconds(60));
            return await _httpClient.SendAsync(request, timeoutSource.Token);
        }
        // Uygun haberleri sırayla analiz eder; tek hata olduğunda kalan haberlerle devam eder.
        public async Task<BatchAnalysisResult> AnalyzeUnanalyzedNewsAsync(
            CancellationToken cancellationToken = default)
        {
            var newsIds = await _context.News
                .Where(x => !x.AiAnalyzedDate.HasValue)
                .OrderByDescending(x => x.PublishDate ?? x.CreatedDate)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            var analyzedNewsCount = 0;
            var failedNewsCount = 0;

            foreach (var newsId in newsIds)
            {
                try
                {
                    await AnalyzeNewsAsync(newsId, cancellationToken);
                    analyzedNewsCount++;

                    // Gemini API'ye arka arkaya çok hızlı istek gitmesini önler.
                    await Task.Delay(1500, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failedNewsCount++;
                    _logger.LogError(exception, "Haber {NewsId} için toplu AI analizi başarısız oldu.", newsId);
                }
            }

            return new BatchAnalysisResult(newsIds.Count, analyzedNewsCount, failedNewsCount);
        }
        private static string CleanHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return "Haber içeriği bulunmuyor.";
            }

            var cleanText = System.Text.RegularExpressions.Regex.Replace(
                html,
                "<.*?>",
                " ");

            cleanText = System.Net.WebUtility.HtmlDecode(cleanText);

            cleanText = System.Text.RegularExpressions.Regex.Replace(
                cleanText,
                @"\s+",
                " ");

            return cleanText.Trim();
        }

        // Model cevabındaki Markdown kod çitlerini kaldırıp geçerli JSON metnini hazırlar.
        private static string CleanJsonText(string text)
        {
            var cleanText = text.Trim();

            if (cleanText.StartsWith("```json"))
            {
                cleanText = cleanText[7..];
            }
            else if (cleanText.StartsWith("```"))
            {
                cleanText = cleanText[3..];
            }

            if (cleanText.EndsWith("```"))
            {
                cleanText = cleanText[..^3];
            }

            return cleanText.Trim();
        }

        private static string? LimitText(
            string? text,
            int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            text = text.Trim();

            if (text.Length <= maximumLength)
            {
                return text;
            }

            return text[..maximumLength];
        }

        private class GeminiAnalysisResult
        {
            [JsonPropertyName("suggestedTitle")]
            public string? SuggestedTitle { get; set; }

            [JsonPropertyName("metaDescription")]
            public string? MetaDescription { get; set; }

            [JsonPropertyName("keywords")]
            public string? Keywords { get; set; }

            [JsonPropertyName("evaluation")]
            public string? Evaluation { get; set; }

            [JsonPropertyName("recommendations")]
            public string? Recommendations { get; set; }
        }
    }
}
