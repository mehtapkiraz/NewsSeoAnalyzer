using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Controllers
{
    // Ana sayfa ve genel hata ekranından sorumlu MVC Controller'ıdır.
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<HomeController> _logger;

        public HomeController(
            ApplicationDbContext context,
            ILogger<HomeController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // Dashboard için toplam kaynak, haber, analiz ve son haber istatistiklerini hazırlar.
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            // Haber sayısı, analiz sayısı ve ortalama tek SQL sorgusunda hesaplanır.
            var newsStatistics = await _context.News
                .AsNoTracking()
                .GroupBy(_ => 1)
                .Select(group => new
                {
                    TotalNews = group.Count(),
                    AnalyzedNews = group.Count(news => news.SeoScore.HasValue),
                    AverageSeoScore = group.Average(news => (double?)news.SeoScore) ?? 0
                })
                .FirstOrDefaultAsync(cancellationToken);

            // Büyük Content ve analiz metinleri ana sayfada kullanılmadığı için SQL'den alınmaz.
            // Bu projection yalnızca ekranda gereken küçük alanları seçerek timeout riskini azaltır.
            var latestNews = await _context.News
                .AsNoTracking()
                .OrderByDescending(x => x.CreatedDate)
                .Select(x => new News
                {
                    Id = x.Id,
                    Title = x.Title,
                    ImageUrl = x.ImageUrl,
                    CreatedDate = x.CreatedDate,
                    SeoScore = x.SeoScore,
                    Url = x.Url,
                    RssSourceId = x.RssSourceId,
                    RssSource = new RssSource
                    {
                        Id = x.RssSource!.Id,
                        Name = x.RssSource.Name,
                        Url = x.RssSource.Url
                    }
                })
                .Take(5)
                .ToListAsync(cancellationToken);

            // Farklı sorgulardan gelen değerler tek ViewModel içinde ekrana gönderilir.
            var dashboardViewModel = new DashboardViewModel
            {
                TotalRssSources = await _context.RssSources
                    .CountAsync(cancellationToken),

                TotalNews = newsStatistics?.TotalNews ?? 0,

                AnalyzedNews = newsStatistics?.AnalyzedNews ?? 0,

                AverageSeoScore = newsStatistics?.AverageSeoScore ?? 0,

                LatestNews = latestNews
            };

            return View(dashboardViewModel);
        }

        // Uygulama hatalarında kullanıcı giriş yapmamış olsa bile hata sayfası gösterilebilir.
        [AllowAnonymous]
        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Error(int? statusCode = null)
        {
            var exceptionFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            var resolvedStatusCode = exceptionFeature != null
                ? StatusCodes.Status500InternalServerError
                : statusCode ?? Response.StatusCode;

            if (resolvedStatusCode < 400)
                resolvedStatusCode = StatusCodes.Status500InternalServerError;

            if (exceptionFeature?.Error != null)
            {
                // Teknik ayrıntı kullanıcıya gösterilmez; yalnızca sunucu loguna yazılır.
                _logger.LogError(
                    exceptionFeature.Error,
                    "{Path} adresi işlenirken beklenmeyen hata oluştu.",
                    exceptionFeature.Path);
            }

            Response.StatusCode = resolvedStatusCode;
            var model = CreateErrorViewModel(resolvedStatusCode);
            model.RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            return View(model);
        }

        private static ErrorViewModel CreateErrorViewModel(int statusCode)
        {
            return statusCode switch
            {
                StatusCodes.Status404NotFound => new ErrorViewModel
                {
                    StatusCode = statusCode,
                    Title = "Sayfa bulunamadı",
                    Message = "Aradığınız sayfa kaldırılmış, taşınmış veya adresi yanlış yazılmış olabilir.",
                    Icon = "bi-search"
                },
                StatusCodes.Status403Forbidden => new ErrorViewModel
                {
                    StatusCode = statusCode,
                    Title = "Bu işlem için yetkiniz yok",
                    Message = "Bu sayfaya veya işleme erişim izniniz bulunmuyor.",
                    Icon = "bi-shield-lock"
                },
                StatusCodes.Status401Unauthorized => new ErrorViewModel
                {
                    StatusCode = statusCode,
                    Title = "Giriş yapmanız gerekiyor",
                    Message = "Bu sayfayı görüntülemek için hesabınızla giriş yapınız.",
                    Icon = "bi-person-lock"
                },
                StatusCodes.Status500InternalServerError => new ErrorViewModel
                {
                    StatusCode = statusCode,
                    Title = "Beklenmeyen bir hata oluştu",
                    Message = "İşleminiz tamamlanamadı. Sorun kaydedildi; lütfen tekrar deneyiniz.",
                    Icon = "bi-exclamation-triangle"
                },
                _ => new ErrorViewModel
                {
                    StatusCode = statusCode,
                    Title = "İstek tamamlanamadı",
                    Message = "İsteğiniz işlenirken bir sorun oluştu. Lütfen tekrar deneyiniz.",
                    Icon = "bi-info-circle"
                }
            };
        }
    }
}
