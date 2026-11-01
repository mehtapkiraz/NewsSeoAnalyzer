using Microsoft.AspNetCore.Authorization;
using NewsSeoAnalyzer.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Controllers
{
    // Haber listeleme, içerik getirme, klasik SEO analizi ve AI analizi isteklerini yönetir.
    // İş kuralları Controller'da tutulmaz; ilgili servis sınıflarına aktarılır.
    [Authorize(Roles = IdentityBootstrapService.AdminRole)]
    public class NewsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly SeoAnalysisService _seoAnalysisService;
        private readonly GeminiService _geminiService;
        private readonly WebPageContentService _webPageContentService;
        private readonly ILogger<NewsController> _logger;
        public NewsController(
            ApplicationDbContext context,
            SeoAnalysisService seoAnalysisService,
            GeminiService geminiService,
            WebPageContentService webPageContentService,
            ILogger<NewsController> logger)
        {
            _context = context;
            _seoAnalysisService = seoAnalysisService;
            _geminiService = geminiService;
            _webPageContentService = webPageContentService;
            _logger = logger;
        }
        // Arama, kaynak ve SEO durumu filtrelerini uygular; sonucu sayfalayarak View'a gönderir.
        public async Task<IActionResult> Index(
     string? searchText,
     string? seoStatus,
     int? rssSourceId,
     int page = 1,
     CancellationToken cancellationToken = default)
        {
            const int pageSize = 10;

            if (page < 1)
            {
                page = 1;
            }

            var newsQuery = _context.News
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                newsQuery = newsQuery.Where(x =>
                    x.Title.Contains(searchText) ||
                    (x.Description != null &&
                     x.Description.Contains(searchText)));
            }

            if (rssSourceId.HasValue)
            {
                newsQuery = newsQuery.Where(x =>
                    x.RssSourceId == rssSourceId.Value);
            }

            if (!string.IsNullOrWhiteSpace(seoStatus))
            {
                switch (seoStatus)
                {
                    case "analyzed":
                        newsQuery = newsQuery.Where(x =>
                            x.SeoScore.HasValue);
                        break;

                    case "unanalyzed":
                        newsQuery = newsQuery.Where(x =>
                            !x.SeoScore.HasValue);
                        break;

                    case "high":
                        newsQuery = newsQuery.Where(x =>
                            x.SeoScore.HasValue &&
                            x.SeoScore.Value >= 80);
                        break;

                    case "medium":
                        newsQuery = newsQuery.Where(x =>
                            x.SeoScore.HasValue &&
                            x.SeoScore.Value >= 50 &&
                            x.SeoScore.Value < 80);
                        break;

                    case "low":
                        newsQuery = newsQuery.Where(x =>
                            x.SeoScore.HasValue &&
                            x.SeoScore.Value < 50);
                        break;
                }
            }

            var totalNewsCount = await newsQuery.CountAsync(cancellationToken);

            var totalPages = (int)Math.Ceiling(
                totalNewsCount / (double)pageSize);

            if (totalPages > 0 && page > totalPages)
            {
                page = totalPages;
            }

            var newsList = await newsQuery
                // CreatedDate indeksli olduğu için büyük tabloda pahalı COALESCE sıralaması yapılmaz.
                .OrderByDescending(x => x.CreatedDate)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                // Liste ekranında kullanılmayan Content, AI ve ayrıntılı analiz alanlarını SQL'den çekme.
                .Select(x => new News
                {
                    Id = x.Id,
                    Title = x.Title,
                    Description = x.Description,
                    Url = x.Url,
                    ImageUrl = x.ImageUrl,
                    PublishDate = x.PublishDate,
                    CreatedDate = x.CreatedDate,
                    SeoScore = x.SeoScore,
                    AiAnalyzedDate = x.AiAnalyzedDate,
                    RssSourceId = x.RssSourceId,
                    RssSource = new RssSource
                    {
                        Id = x.RssSource!.Id,
                        Name = x.RssSource.Name,
                        Url = x.RssSource.Url
                    }
                })
                .ToListAsync(cancellationToken);

            var viewModel = new NewsListViewModel
            {
                NewsList = newsList,

                RssSources = await _context.RssSources
                    .AsNoTracking()
                    .OrderBy(x => x.Name)
                    .Select(x => new RssSource
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Url = x.Url,
                        IsActive = x.IsActive
                    })
                    .ToListAsync(cancellationToken),

                SearchText = searchText,
                SeoStatus = seoStatus,
                RssSourceId = rssSourceId,

                CurrentPage = page,
                TotalPages = totalPages,
                TotalNewsCount = totalNewsCount
            };

            return View(viewModel);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Tek bir haber için teknik ve içerik odaklı SEO analizini başlatır.
        public async Task<IActionResult> Analyze(
            int id,
            string? returnUrl = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await _seoAnalysisService.AnalyzeNewsAsync(id, cancellationToken);

                TempData["SuccessMessage"] =
                    "Haberin SEO analizi başarıyla tamamlandı.";
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "{NewsId} haberinin SEO analizi başarısız oldu.", id);
                TempData["ErrorMessage"] = "SEO analizi tamamlanamadı. Lütfen tekrar deneyiniz.";
            }

            return RedirectToLocalUrl(returnUrl) ??
                   RedirectToAction(nameof(Index));
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Tek haberi Gemini servisine gönderir ve AI önerilerini haber kaydına yazar.
        public async Task<IActionResult> AiAnalyze(int id, string? returnUrl = null)
        {
            try
            {
                await _geminiService.AnalyzeNewsAsync(id);

                TempData["SuccessMessage"] =
                    "Haberin yapay zekâ analizi başarıyla tamamlandı.";
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "{NewsId} haberinin AI analizi başarısız oldu.", id);
                TempData["ErrorMessage"] = "Yapay zekâ analizi tamamlanamadı. Lütfen tekrar deneyiniz.";
            }

            return RedirectToLocalUrl(returnUrl) ??
                   RedirectToAction(nameof(Details), new { id });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Kaynak sayfayı açıp ön yüzdeki başlık, spot ve ana içeriği getirir.
        public async Task<IActionResult> FetchContent(
            int id,
            string? returnUrl = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await _webPageContentService.FetchAndSaveContentAsync(id, cancellationToken);

                TempData["SuccessMessage"] =
                    "Haberin gerçek içeriği başarıyla alındı.";
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "{NewsId} haberinin içeriği alınamadı.", id);
                TempData["ErrorMessage"] = "Haber içeriği alınamadı. Lütfen tekrar deneyiniz.";
            }

            return RedirectToLocalUrl(returnUrl) ??
                   RedirectToAction(nameof(Details), new { id });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Filtreye uyan haberleri toplu SEO analizinden geçirir ve işlem sayılarını bildirir.
        public async Task<IActionResult> AnalyzeAll(
            string? returnUrl = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var result =
                    await _seoAnalysisService.AnalyzeUnanalyzedNewsAsync(cancellationToken);

                if (result.Total == 0)
                {
                    TempData["SuccessMessage"] =
                        "Analiz edilmemiş haber bulunmuyor.";
                }
                else
                {
                    TempData["SuccessMessage"] =
                        $"Toplu SEO analizi tamamlandı: {result.Succeeded} başarılı, {result.Failed} başarısız.";
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "Toplu SEO analizi başarısız oldu.");
                TempData["ErrorMessage"] = "Toplu SEO analizi tamamlanamadı. Lütfen tekrar deneyiniz.";
            }

            return RedirectToLocalUrl(returnUrl) ??
                   RedirectToAction(nameof(Index));
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        // Filtreye uyan bütün haberleri sabit kayıt sınırı olmadan AI analizinden geçirir.
        public async Task<IActionResult> AiAnalyzeAll(
            string? returnUrl = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var result =
                    await _geminiService.AnalyzeUnanalyzedNewsAsync(cancellationToken);

                if (result.Total == 0)
                {
                    TempData["SuccessMessage"] =
                        "AI analizi yapılmamış haber bulunamadı veya analiz sırasında işlem tamamlanamadı.";
                }
                else
                {
                    TempData["SuccessMessage"] =
                        $"Toplu AI analizi tamamlandı: {result.Succeeded} başarılı, {result.Failed} başarısız.";
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "Toplu AI analizi başarısız oldu.");
                TempData["ErrorMessage"] = "Toplu yapay zekâ analizi tamamlanamadı. Lütfen tekrar deneyiniz.";
            }

            return RedirectToLocalUrl(returnUrl) ??
                   RedirectToAction(nameof(Index));
        }
        // Haber ve RSS kaynağı bilgilerini analiz detay ekranına taşır.
        public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
        {
            var news = await _context.News
                .AsNoTracking()
                .Include(x => x.RssSource)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (news == null)
            {
                return NotFound();
            }

            return View(news);
        }

        // Açık yönlendirme açığını önlemek için yalnızca uygulama içi adreslere döner.
        private IActionResult? RedirectToLocalUrl(string? returnUrl)
        {
            return !string.IsNullOrWhiteSpace(returnUrl) &&
                   Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : null;
        }
    }
}
