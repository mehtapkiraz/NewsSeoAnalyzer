using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using System.Text.RegularExpressions;

namespace NewsSeoAnalyzer.Services
{
    // İçerik, meta, structured data, teknik yapı ve PageSpeed sonuçlarını birleştirerek SEO puanı üretir.
    public class SeoAnalysisService
    {
        private readonly ApplicationDbContext _context;
        private readonly MetaAnalysisService _metaAnalysisService;
        private readonly StructuredDataAnalysisService _structuredDataAnalysisService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly SeoAnalysisOptions _options;
        private readonly IConfiguration _configuration;
        private readonly ILogger<SeoAnalysisService> _logger;
        private readonly PageSpeedInsightsService? _pageSpeedInsightsService;

        public SeoAnalysisService(
    ApplicationDbContext context,
    MetaAnalysisService metaAnalysisService,
    StructuredDataAnalysisService structuredDataAnalysisService,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<SeoAnalysisService>? logger = null,
    PageSpeedInsightsService? pageSpeedInsightsService = null)
        {
            _context = context;
            _metaAnalysisService = metaAnalysisService;
            _structuredDataAnalysisService = structuredDataAnalysisService;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SeoAnalysisService>.Instance;
            _pageSpeedInsightsService = pageSpeedInsightsService;
            _options = configuration
                .GetSection("SeoAnalysis")
                .Get<SeoAnalysisOptions>() ?? new SeoAnalysisOptions();
        }

        // Tek haberin bütün analiz aşamalarını çalıştırır ve kategori puanlarını veritabanına kaydeder.
        public async Task AnalyzeNewsAsync(
            int newsId,
            CancellationToken cancellationToken = default)
        {
            var news = await _context.News
                .FirstOrDefaultAsync(x => x.Id == newsId, cancellationToken);

            if (news == null)
            {
                throw new Exception(
                    "Analiz edilecek haber bulunamadı.");
            }

            var score = 0;
            var recommendations = new List<string>();

            string? pageHtml = null;
            DownloadedPage? downloadedPage = null;
            ArticleContentAnalysis? articleContentAnalysis = null;
            Exception? pageDownloadException = null;

            try
            {
                var httpClient = _httpClientFactory.CreateClient();
                var pageDownloader = new WebPageDownloader(httpClient);

                downloadedPage = await pageDownloader.DownloadPageAsync(
                    news.Url, cancellationToken: cancellationToken);
                pageHtml = downloadedPage.Content;

                articleContentAnalysis =
                    WebPageContentService.AnalyzeArticleContent(
                        pageHtml);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                pageDownloadException = exception;
            }

            var cleanTitle = CleanHtml(
                !string.IsNullOrWhiteSpace(articleContentAnalysis?.VisibleTitle)
                    ? articleContentAnalysis.VisibleTitle
                    : news.Title);
            var cleanDescription = CleanHtml(
                !string.IsNullOrWhiteSpace(articleContentAnalysis?.VisibleDescription)
                    ? articleContentAnalysis.VisibleDescription
                    : news.Description);

            var contentForAnalysis =
                !string.IsNullOrWhiteSpace(
                    articleContentAnalysis?.Text)
                    ? articleContentAnalysis.Text
                    : news.Content;

            var cleanContent = CleanHtml(contentForAnalysis);

            var titleWords = GetWords(cleanTitle);
            var descriptionWords = GetWords(cleanDescription);
            var contentWords = GetWords(cleanContent);

            /*
             * 1. TITLE ANALİZİ
             * Toplam: 20 puan
             */

            recommendations.Add("── TITLE ANALİZİ ──");

            // Title mevcut mu? 4 puan
            if (string.IsNullOrWhiteSpace(cleanTitle))
            {
                AddError(
    recommendations,
    "Title bulunamadı.");
            }
            else
            {
                score += 4;
                AddInformation(
    recommendations,
    "Title alanı bulunmaktadır.");
            }

            // Title uzunluğu: 6 puan
            if (!string.IsNullOrWhiteSpace(cleanTitle))
            {
                if (cleanTitle.Length >= _options.MinimumTitleLength &&
                    cleanTitle.Length <= _options.MaximumTitleLength)
                {
                    score += 6;

                    AddSuccess(
    recommendations,
    $"Title uzunluğu uygundur: {cleanTitle.Length} karakter.");
                }
                else if (cleanTitle.Length < 30)
                {
                    score += 2;

                    AddWarning(
    recommendations,
    $"Title kısa: {cleanTitle.Length} karakter. " +
    "30-70 karakter arasında olması önerilir.");
                }
                else
                {
                    score += 3;

                    AddWarning(
    recommendations,
    $"Title uzun: {cleanTitle.Length} karakter. " +
    "30-70 karakter arasında olması önerilir.");
                }
            }

            // Title kelime sayısı: 4 puan
            if (titleWords.Count >= 4 &&
                titleWords.Count <= 12)
            {
                score += 4;

                AddSuccess(
    recommendations,
    $"Title kelime sayısı uygundur: {titleWords.Count} kelime.");
            }
            else if (titleWords.Count > 0)
            {
                score += 1;

                AddWarning(
    recommendations,
    $"Title {titleWords.Count} kelimeden oluşuyor. " +
    "4-12 kelime arasında olması önerilir.");
            }

            // Tamamı büyük harf mi? 3 puan
            if (!string.IsNullOrWhiteSpace(cleanTitle))
            {
                var uppercaseRatio =
                    CalculateUppercaseRatio(cleanTitle);

                if (uppercaseRatio <= 0.60)
                {
                    score += 3;

                    AddSuccess(
    recommendations,
    "Title içerisinde aşırı büyük harf kullanımı yoktur.");
                }
                else
                {
                    AddWarning(
    recommendations,
    "Title içerisinde aşırı büyük harf kullanımı bulunmaktadır.");
                }
            }

            // Gereksiz noktalama: 3 puan
            if (!HasExcessivePunctuation(cleanTitle))
            {
                score += 3;

                AddSuccess(
    recommendations,
    "Title içerisinde aşırı noktalama işareti kullanılmamıştır.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Title içerisinde gereksiz veya tekrarlanan noktalama işaretleri bulunmaktadır.");
            }

            /*
             * 2. DESCRIPTION / SPOT ANALİZİ
             * Toplam: 15 puan
             */

            recommendations.Add("── DESCRIPTION / SPOT ANALİZİ ──");

            // Description mevcut mu? 4 puan
            if (string.IsNullOrWhiteSpace(cleanDescription))
            {
                AddError(
    recommendations,
    "Description veya spot metni bulunamadı.");
            }
            else
            {
                score += 4;

                AddInformation(
    recommendations,
    "Description / spot alanı bulunmaktadır.");
            }

            // Description uzunluğu: 5 puan
            if (!string.IsNullOrWhiteSpace(cleanDescription))
            {
                if (cleanDescription.Length >= _options.MinimumDescriptionLength &&
                    cleanDescription.Length <= _options.MaximumDescriptionLength)
                {
                    score += 5;

                    AddSuccess(
    recommendations,
    $"Description uzunluğu uygundur: " +
    $"{cleanDescription.Length} karakter.");
                }
                else if (cleanDescription.Length < 120)
                {
                    score += 2;

                    AddWarning(
    recommendations,
    $"Description kısa: {cleanDescription.Length} karakter. " +
    "En az 120 karakter olması önerilir.");
                }
                else
                {
                    score += 3;

                    AddWarning(
    recommendations,
    $"Description uzun: {cleanDescription.Length} karakter. " +
    "Daha kısa ve anlaşılır hâle getirilebilir.");
                }
            }

            // Description kelime sayısı: 2 puan
            if (descriptionWords.Count >= 15 &&
                descriptionWords.Count <= 50)
            {
                score += 2;

                AddSuccess(
    recommendations,
    $"Description kelime sayısı uygundur: " +
    $"{descriptionWords.Count} kelime.");
            }
            else if (descriptionWords.Count > 0)
            {
                AddWarning(
    recommendations,
    $"Description {descriptionWords.Count} kelimeden oluşuyor. " +
    "15-50 kelime arasında olması önerilir.");
            }

            // Title ile aynı mı? 2 puan
            if (!string.IsNullOrWhiteSpace(cleanDescription) &&
                !string.Equals(
                    cleanTitle,
                    cleanDescription,
                    StringComparison.OrdinalIgnoreCase))
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Description, Title metninin birebir tekrarı değildir.");
            }
            else if (!string.IsNullOrWhiteSpace(cleanDescription))
            {
                AddWarning(
    recommendations,
    "Description, Title metniyle tamamen aynıdır. " +
    "Farklı ve açıklayıcı bir spot kullanılmalıdır.");
            }

            // Fazla HTML etiketi var mı? 2 puan
            var descriptionHtmlTagCount =
                CountHtmlTags(news.Description);

            if (descriptionHtmlTagCount <= 3)
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Description içerisinde gereksiz HTML etiketi bulunmamaktadır.");
            }
            else
            {
                AddWarning(
    recommendations,
    $"Description içerisinde {descriptionHtmlTagCount} HTML etiketi bulundu. " +
    "Spot metninin sade olması önerilir.");
            }

            /*
             * 3. CONTENT ANALİZİ
             * Toplam: 35 puan
             */

            recommendations.Add("── CONTENT ANALİZİ ──");

            // Content mevcut mu? 5 puan
            if (string.IsNullOrWhiteSpace(cleanContent))
            {
                AddError(
    recommendations,
    "Content alanı bulunamadı. Ayrıntılı içerik analizi yapılamadı.");
            }
            else
            {
                score += 5;

                AddInformation(
    recommendations,
    "Content alanı bulunmaktadır.");
            }

            // Kelime sayısı: 10 puan
            if (contentWords.Count >= _options.StrongContentWordCount)
            {
                score += 10;

                AddSuccess(
    recommendations,
    $"Content uzunluğu güçlüdür: {contentWords.Count} kelime.");
            }
            else if (contentWords.Count >= _options.RecommendedContentWordCount)
            {
                score += 8;

                AddSuccess(
    recommendations,
    $"Content uzunluğu yeterlidir: {contentWords.Count} kelime.");
            }
            else if (contentWords.Count >= 150)
            {
                score += 4;

                AddWarning(
    recommendations,
    $"Content kısa: {contentWords.Count} kelime. " +
    "En az 300 kelime önerilir.");
            }
            else if (contentWords.Count > 0)
            {
                score += 1;

                AddError(
    recommendations,
    $"Content çok kısa: {contentWords.Count} kelime.");
            }

            // Paragraf sayısı: 4 puan
            var paragraphCount =
                articleContentAnalysis?.ParagraphCount ??
                CountParagraphs(news.Content);

            if (paragraphCount >= 4)
            {
                score += 4;

                AddSuccess(
    recommendations,
    $"Content paragraf yapısı uygundur: " +
    $"{paragraphCount} paragraf.");
            }
            else if (paragraphCount > 0)
            {
                score += 1;

                AddWarning(
    recommendations,
    $"Content yalnızca {paragraphCount} paragraftan oluşuyor. " +
    "İçeriğin paragraflara ayrılması önerilir.");
            }
            else
            {
                AddError(
    recommendations,
    "Content içerisinde belirgin paragraf yapısı bulunamadı.");
            }

            // Ortalama cümle uzunluğu: 4 puan
            var sentenceCount =
                CountSentences(cleanContent);

            var averageSentenceLength =
                sentenceCount > 0
                    ? contentWords.Count / (double)sentenceCount
                    : 0;

            if (averageSentenceLength >= 8 &&
                averageSentenceLength <= 25)
            {
                score += 4;

                AddSuccess(
    recommendations,
    $"Ortalama cümle uzunluğu uygundur: " +
    $"{averageSentenceLength:0.0} kelime.");
            }
            else if (sentenceCount > 0)
            {
                score += 1;

                AddWarning(
    recommendations,
    $"Ortalama cümle uzunluğu " +
    $"{averageSentenceLength:0.0} kelimedir. " +
    "8-25 kelime arası önerilir.");
            }

            // Alt başlık kontrolü: 4 puan
            var headingCount =
                articleContentAnalysis?.HeadingCount ??
                CountHtmlTag(news.Content, "h2") +
                CountHtmlTag(news.Content, "h3");

            if (headingCount >= 2)
            {
                score += 4;

                AddSuccess(
    recommendations,
    $"Content içerisinde {headingCount} alt başlık bulunmaktadır.");
            }
            else if (headingCount == 1)
            {
                score += 2;

                AddWarning(
    recommendations,
    "Content içerisinde yalnızca bir alt başlık bulunmaktadır.");
            }
            else
            {
                AddError(
    recommendations,
    "Content içerisinde H2 veya H3 alt başlık bulunamadı.");
            }

            // Bağlantı kontrolü: 3 puan
            var linkCount =
                articleContentAnalysis?.LinkCount ??
                CountHtmlTag(news.Content, "a");

            if (linkCount >= 1)
            {
                score += 3;

                AddInformation(
    recommendations,
    $"Content içerisinde {linkCount} bağlantı bulunmaktadır.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Content içerisinde iç veya dış bağlantı bulunamadı.");
            }

            // İçerik görsellerinin alt etiketi: 3 puan
            var contentImageCount =
                articleContentAnalysis?.ImageCount ??
                CountHtmlTag(news.Content, "img");

            var imagesWithAltCount =
                articleContentAnalysis?.ImagesWithAltCount ??
                CountImagesWithAlt(news.Content);

            if (contentImageCount == 0)
            {
                AddWarning(
    recommendations,
    "Content içerisinde ek görsel bulunamadı.");
            }
            else if (imagesWithAltCount == contentImageCount)
            {
                score += 3;

                AddSuccess(
    recommendations,
    $"Content içerisindeki {contentImageCount} görselin " +
    "tamamında alt etiketi bulunmaktadır.");
            }
            else
            {
                score += 1;

                AddWarning(
    recommendations,
    $"Content içerisinde {contentImageCount} görsel var; " +
    $"yalnızca {imagesWithAltCount} görselde alt etiketi bulunuyor.");
            }

            // Title ve Content ilişkisi: 2 puan
            var titleContentOverlap =
                CalculateWordOverlap(
                    titleWords,
                    contentWords);

            if (titleContentOverlap >= 0.40)
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Title ile Content arasında güçlü bir kelime ilişkisi bulunmaktadır.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Title ile Content arasındaki kelime ilişkisi zayıftır.");
            }

            /*
             * 4. GÖRSEL ANALİZİ
             * Toplam: 10 puan
             */

            recommendations.Add("── GÖRSEL ANALİZİ ──");

            // Ana görsel var mı? 4 puan
            if (!string.IsNullOrWhiteSpace(news.ImageUrl))
            {
                score += 4;

                AddInformation(
    recommendations,
    "Haberde ana görsel bulunmaktadır.");
            }
            else
            {
                AddError(
    recommendations,
    "Haberde ana görsel bulunmamaktadır.");
            }

            // Görsel URL geçerli mi? 3 puan
            if (IsValidHttpUrl(news.ImageUrl))
            {
                score += 3;

                AddSuccess(
    recommendations,
    "Görsel adresi geçerli bir URL'dir.");
            }
            else if (!string.IsNullOrWhiteSpace(news.ImageUrl))
            {
                AddError(
    recommendations,
    "Görsel adresi geçerli bir URL değildir.");
            }

            // Görsel HTTPS mi? 3 puan
            if (IsHttpsUrl(news.ImageUrl))
            {
                score += 3;

                AddSuccess(
    recommendations,
    "Görsel güvenli HTTPS bağlantısı kullanmaktadır.");
            }
            else if (!string.IsNullOrWhiteSpace(news.ImageUrl))
            {
                AddWarning(
    recommendations,
    "Görsel bağlantısının HTTPS kullanması önerilir.");
            }

            /*
             * 5. URL VE TARİH ANALİZİ
             * Toplam: 10 puan
             */

            recommendations.Add("── URL VE TARİH ANALİZİ ──");

            // Yayın tarihi: 4 puan
            if (news.PublishDate.HasValue)
            {
                score += 4;

                AddInformation(
    recommendations,
    "Haberin yayın tarihi bulunmaktadır.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Haberin yayın tarihi bulunamadı.");
            }

            // URL geçerli mi? 4 puan
            if (IsValidHttpUrl(news.Url))
            {
                score += 4;

                AddSuccess(
    recommendations,
    "Haber URL adresi geçerlidir.");
            }
            else
            {
                AddError(
    recommendations,
    "Haber URL adresi geçerli değildir.");
            }

            // URL okunabilir mi? 2 puan
            if (IsSeoFriendlyUrl(news.Url))
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Haber URL yapısı okunabilir ve SEO dostudur.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Haber URL yapısı daha kısa ve okunabilir hâle getirilebilir.");
            }

            /*
             * 6. ALANLAR ARASI UYUM
             * Toplam: 10 puan
             */

            recommendations.Add("── TITLE, DESCRIPTION VE CONTENT UYUMU ──");

            // Title - Description uyumu: 3 puan
            var titleDescriptionOverlap =
                CalculateWordOverlap(
                    titleWords,
                    descriptionWords);

            if (titleDescriptionOverlap >= 0.30)
            {
                score += 3;

                AddSuccess(
    recommendations,
    "Title ile Description birbiriyle uyumludur.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Title ile Description arasındaki içerik ilişkisi zayıftır.");
            }

            // Description - Content uyumu: 3 puan
            var descriptionContentOverlap =
                CalculateWordOverlap(
                    descriptionWords,
                    contentWords);

            if (descriptionContentOverlap >= 0.25)
            {
                score += 3;

                AddSuccess(
    recommendations,
    "Description ile Content birbiriyle uyumludur.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Description ile Content arasındaki içerik ilişkisi zayıftır.");
            }

            // Aşırı kelime tekrarı: 2 puan
            if (!HasExcessiveWordRepetition(contentWords))
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Content içerisinde aşırı kelime tekrarı bulunmamaktadır.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Content içerisinde bazı kelimeler aşırı tekrar edilmektedir.");
            }

            // İlk bölüm Title ile ilişkili mi? 2 puan
            var firstContentPart =
                cleanContent.Length > 400
                    ? cleanContent[..400]
                    : cleanContent;

            var firstContentWords =
                GetWords(firstContentPart);

            var firstPartOverlap =
                CalculateWordOverlap(
                    titleWords,
                    firstContentWords);

            if (firstPartOverlap >= 0.30)
            {
                score += 2;

                AddSuccess(
    recommendations,
    "Content başlangıcı Title konusunu desteklemektedir.");
            }
            else
            {
                AddWarning(
    recommendations,
    "Content başlangıcında Title konusunun daha net açıklanması önerilir.");
            }

            /*
 * Mevcut içerik SEO analizi daha önce 100 puan
 * üzerinden hesaplanıyordu.
 *
 * Yeni sistemde bu bölüm toplam puanın
             * yüzde 60'ını oluşturacaktır.
 */
            var contentSeoScore = (int)Math.Round(
                Math.Min(score, 100) *
                (_options.ContentMaximumScore / 100d));

            /*
             * Gerçek haber sayfasındaki meta ve head
             * etiketleri analiz edilir.
             */
            var metaSeoScore = 0;

            try
            {
                if (pageHtml == null)
                {
                    throw pageDownloadException ??
                          new Exception(
                              "Haber sayfası HTML içeriği alınamadı.");
                }

                var metaAnalysisResult =
                    _metaAnalysisService.AnalyzeHtml(
                        news.Url,
                        pageHtml,
                        cleanTitle,
                        cleanDescription,
                        downloadedPage);

                metaSeoScore = (int)Math.Round(
                    Math.Min(metaAnalysisResult.Score, metaAnalysisResult.MaximumScore) *
                    (_options.MetaMaximumScore / (double)metaAnalysisResult.MaximumScore));

                recommendations.AddRange(
                    metaAnalysisResult.Recommendations);


            }
            catch (Exception exception)
            {
                /*
                 * Haber sayfası engellenirse veya erişilemezse
                 * bütün SEO analizinin başarısız olmasını önler.
                 */
                recommendations.Add(
                    "── TITLE, DESCRIPTION VE HEAD ANALİZİ ──");

                recommendations.Add(
                    "Gerçek haber sayfasının meta analizi tamamlanamadı.");

                _logger.LogWarning(exception,
                    "Haber {NewsId} için meta ve head analizi tamamlanamadı.", news.Id);

            }

            var technicalSeoScore = 0;
            if (pageHtml != null)
            {
                var technicalResult = new TechnicalAnalysisService().AnalyzeHtml(news.Url, pageHtml);
                technicalSeoScore = (int)Math.Round(
                    technicalResult.Score * (_options.TechnicalMaximumScore / (double)technicalResult.MaximumScore));
                recommendations.AddRange(technicalResult.Recommendations);
            }
            else
            {
                recommendations.Add("── TEKNİK SEO / HTML-CSS-JAVASCRIPT ANALİZİ ──");
                AddError(recommendations, "HTML alınamadığı için teknik sayfa analizi yapılamadı.");
            }

            var pageSpeedService = _pageSpeedInsightsService ?? new PageSpeedInsightsService(
                _httpClientFactory.CreateClient(), _configuration);
            var pageSpeedResult = await pageSpeedService.AnalyzeAsync(news.Url, cancellationToken);
            recommendations.AddRange(pageSpeedResult.Recommendations);

            /*
             * İçerik ve teknik meta puanlarını birleştirir.
             */
            /*
 * Structured Data / JSON-LD analizi
 */
            var structuredDataScore = 0;

            try
            {
                if (pageHtml == null)
                {
                    throw pageDownloadException ??
                          new Exception(
                              "Haber sayfası HTML içeriği alınamadı.");
                }

                var structuredDataResult =
                    _structuredDataAnalysisService.AnalyzeHtml(
                        news.Url,
                        pageHtml,
                        cleanTitle,
                        cleanDescription,
                        news.ImageUrl,
                        news.PublishDate);

                structuredDataScore = Math.Min(
                    structuredDataResult.Score,
                    structuredDataResult.MaximumScore);

                recommendations.AddRange(
                    structuredDataResult.Recommendations);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                recommendations.Add(
                    "── STRUCTURED DATA ANALİZİ ──");

                recommendations.Add(
                    "Structured Data analizi tamamlanamadı.");

                _logger.LogWarning(exception,
                    "Haber {NewsId} için structured data analizi tamamlanamadı.", news.Id);
            }

            /*
             * Toplam puan
             */
            var totalSeoScore =
                contentSeoScore +
                metaSeoScore +
                structuredDataScore +
                technicalSeoScore;

            totalSeoScore = Math.Clamp(
                totalSeoScore,
                0,
                100);

            recommendations.Add(
                "── PUAN ÖZETİ ──");

            recommendations.Add(
                $"İçerik SEO puanı: {contentSeoScore} / {_options.ContentMaximumScore}.");

            recommendations.Add(
                $"Title, Description ve Head puanı: {metaSeoScore} / {_options.MetaMaximumScore}.");

            recommendations.Add(
                $"Structured Data puanı: {structuredDataScore} / 15.");

            recommendations.Add(
                $"Teknik SEO puanı: {technicalSeoScore} / {_options.TechnicalMaximumScore}.");

            recommendations.Add(
                $"Toplam SEO puanı: {totalSeoScore} / 100.");

            var analyzedDate = DateTime.Now;
            var storedRecommendations = string.Join(
                Environment.NewLine,
                recommendations);

            news.SeoScore = totalSeoScore;
            news.ContentSeoScore = contentSeoScore;
            news.MetaSeoScore = metaSeoScore;
            news.StructuredDataSeoScore = structuredDataScore;
            news.TechnicalSeoScore = technicalSeoScore;
            news.PageSpeedPerformanceScore = pageSpeedResult.PerformanceScore;
            news.PageSpeedAccessibilityScore = pageSpeedResult.AccessibilityScore;
            news.PageSpeedBestPracticesScore = pageSpeedResult.BestPracticesScore;
            news.PageSpeedSeoScore = pageSpeedResult.SeoScore;
            news.LargestContentfulPaintMs = pageSpeedResult.LargestContentfulPaintMs;
            news.CumulativeLayoutShift = pageSpeedResult.CumulativeLayoutShift;
            news.TotalBlockingTimeMs = pageSpeedResult.TotalBlockingTimeMs;
            news.SeoRecommendations = storedRecommendations;
            news.SeoAnalyzedDate = analyzedDate;

            await _context.SaveChangesAsync(cancellationToken);
        }

        // Filtreye uyan haberleri toplu analiz eder; başarısız kayıtları sayıp işleme devam eder.
        public async Task<BatchAnalysisResult> AnalyzeUnanalyzedNewsAsync(
            CancellationToken cancellationToken = default)
        {
            var newsIds = await _context.News
                .Where(x => !x.SeoScore.HasValue)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            var succeeded = 0;
            var failed = 0;
            foreach (var newsId in newsIds)
            {
                try
                {
                    await AnalyzeNewsAsync(newsId, cancellationToken);
                    succeeded++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failed++;
                    _logger.LogError(exception, "Haber {NewsId} için toplu SEO analizi başarısız oldu.", newsId);
                }
            }

            return new BatchAnalysisResult(newsIds.Count, succeeded, failed);
        }

        // HTML etiketlerini ve kodlanmış karakterleri temizleyerek ölçülebilir düz metin üretir.
        private static string CleanHtml(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var textWithoutHtml = Regex.Replace(
                text,
                "<.*?>",
                " ");

            textWithoutHtml =
                System.Net.WebUtility.HtmlDecode(
                    textWithoutHtml);

            textWithoutHtml = Regex.Replace(
                textWithoutHtml,
                @"\s+",
                " ");

            return textWithoutHtml.Trim();
        }

        private static List<string> GetWords(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new List<string>();
            }

            return Regex.Matches(
                    text.ToLowerInvariant(),
                    @"[\p{L}\p{N}]+")
                .Select(x => x.Value)
                .Where(x => x.Length > 2)
                .ToList();
        }

        private static double CalculateUppercaseRatio(
            string text)
        {
            var letters = text
                .Where(char.IsLetter)
                .ToList();

            if (letters.Count == 0)
            {
                return 0;
            }

            var uppercaseCount =
                letters.Count(char.IsUpper);

            return uppercaseCount /
                   (double)letters.Count;
        }

        private static bool HasExcessivePunctuation(
            string text)
        {
            return Regex.IsMatch(
                text,
                @"[!?.,]{2,}");
        }

        private static int CountHtmlTags(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return 0;
            }

            return Regex.Matches(
                html,
                @"<[^>]+>")
                .Count;
        }

        private static int CountHtmlTag(
            string? html,
            string tagName)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return 0;
            }

            return Regex.Matches(
                html,
                $@"<{tagName}\b[^>]*>",
                RegexOptions.IgnoreCase)
                .Count;
        }

        private static int CountParagraphs(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return 0;
            }

            var htmlParagraphCount =
                CountHtmlTag(html, "p");

            if (htmlParagraphCount > 0)
            {
                return htmlParagraphCount;
            }

            return html
                .Split(
                    new[]
                    {
                        "\r\n\r\n",
                        "\n\n"
                    },
                    StringSplitOptions.RemoveEmptyEntries)
                .Length;
        }

        private static int CountSentences(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }

            return Regex.Split(
                    text,
                    @"[.!?]+")
                .Count(x =>
                    !string.IsNullOrWhiteSpace(x));
        }

        private static int CountImagesWithAlt(
            string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return 0;
            }

            var imageTags = Regex.Matches(
                html,
                @"<img\b[^>]*>",
                RegexOptions.IgnoreCase);

            return imageTags.Count(image =>
                Regex.IsMatch(
                    image.Value,
                    @"\balt\s*=\s*[""'][^""']+[""']",
                    RegexOptions.IgnoreCase));
        }

        // İki metindeki ortak kelime oranını hesaplayarak konu uyumunu ölçmeye yardım eder.
        private static double CalculateWordOverlap(
            List<string> firstWords,
            List<string> secondWords)
        {
            if (firstWords.Count == 0 ||
                secondWords.Count == 0)
            {
                return 0;
            }

            var firstSet =
                firstWords.ToHashSet();

            var secondSet =
                secondWords.ToHashSet();

            var commonWordCount =
                firstSet.Intersect(secondSet).Count();

            return commonWordCount /
                   (double)firstSet.Count;
        }

        private static bool HasExcessiveWordRepetition(
            List<string> words)
        {
            if (words.Count < 20)
            {
                return false;
            }

            var mostRepeatedWordCount =
                words.GroupBy(x => x)
                    .Max(x => x.Count());

            var repetitionRatio =
                mostRepeatedWordCount /
                (double)words.Count;

            return repetitionRatio > 0.08;
        }

        private static bool IsValidHttpUrl(
            string? url)
        {
            return Uri.TryCreate(
                       url,
                       UriKind.Absolute,
                       out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp ||
                    uri.Scheme == Uri.UriSchemeHttps);
        }

        private static bool IsHttpsUrl(
            string? url)
        {
            return Uri.TryCreate(
                       url,
                       UriKind.Absolute,
                       out var uri) &&
                   uri.Scheme == Uri.UriSchemeHttps;
        }

        private static bool IsSeoFriendlyUrl(
            string? url)
        {
            if (!Uri.TryCreate(
                    url,
                    UriKind.Absolute,
                    out var uri))
            {
                return false;
            }

            var path =
                uri.AbsolutePath.ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(path) ||
                path == "/")
            {
                return false;
            }

            var hasQuery =
                !string.IsNullOrWhiteSpace(uri.Query);

            var hasUnreadableCharacters =
                Regex.IsMatch(
                    path,
                    @"[%_]{2,}");

            var hasLongNumberSequence =
                Regex.IsMatch(
                    path,
                    @"\d{8,}");

            return !hasQuery &&
                   !hasUnreadableCharacters &&
                   !hasLongNumberSequence;
        }
        private static void AddSuccess(
    List<string> recommendations,
    string message)
        {
            recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Success,
                    Message = message
                }.ToStorageString());
        }

        private static void AddInformation(
            List<string> recommendations,
            string message)
        {
            recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Information,
                    Message = message
                }.ToStorageString());
        }

        private static void AddWarning(
            List<string> recommendations,
            string message)
        {
            recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Warning,
                    Message = message
                }.ToStorageString());
        }

        private static void AddError(
            List<string> recommendations,
            string message)
        {
            recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Error,
                    Message = message
                }.ToStorageString());
        }
    }
}
