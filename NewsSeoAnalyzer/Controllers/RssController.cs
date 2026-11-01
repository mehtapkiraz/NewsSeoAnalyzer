using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Controllers
{
    // RSS kaynaklarını değiştirmek ve manuel haber çekmek yalnızca Admin rolüne açıktır.
    [Authorize(Roles = IdentityBootstrapService.AdminRole)]
    public class RssController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly RssService _rssService;
        private readonly ILogger<RssController> _logger;

        public RssController(
    ApplicationDbContext context,
            RssService rssService,
            ILogger<RssController> logger)
        {
            _context = context;
            _rssService = rssService;
            _logger = logger;
        }
        // Kayıtlı RSS kaynaklarını en yeni eklenenden başlayarak listeler.
        public async Task<IActionResult> Index()
        {
            var rssSources = await _context.RssSources
                .AsNoTracking()
                .OrderByDescending(rss => rss.CreatedDate)
                .ToListAsync();

            return View(rssSources);
        }
        // GET isteği boş ekleme formunu gösterir.
        [HttpGet]
        public IActionResult Create()
        {
            return View();
        }

        // POST isteği form verisini doğrular ve geçerliyse yeni kaynağı kaydeder.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            RssSource rssSource,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(rssSource);
            }

            rssSource.Url = rssSource.Url.Trim();
            try
            {
                await _rssService.ValidateFeedUrlAsync(rssSource.Url, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                ModelState.AddModelError(nameof(rssSource.Url), exception.Message);
                return View(rssSource);
            }

            rssSource.CreatedDate = DateTime.Now;

            _context.RssSources.Add(rssSource);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
        // Düzenlenecek RSS kaynağını bulup forma gönderir; yoksa 404 döndürür.
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var rssSource = await _context.RssSources.FindAsync(id);

            if (rssSource == null)
            {
                return NotFound();
            }

            return View(rssSource);
        }
        // Silme işleminden önce kullanıcıya kaynak bilgilerini gösteren onay sayfasını açar.
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var rssSource = await _context.RssSources.FindAsync(id);

            if (rssSource == null)
            {
                return NotFound();
            }

            return View(rssSource);
        }
        // Seçilen kaynağın haberlerini RssService üzerinden indirip kaydeder.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FetchNews(
            int id,
            CancellationToken cancellationToken = default)
        {
            // Harici RSS isteğinde oluşabilecek hatalar yakalanarak kullanıcıya anlaşılır mesaj verilir.
            try
            {
                var addedNewsCount =
                    await _rssService.FetchAndSaveNewsAsync(id, cancellationToken);

                TempData["SuccessMessage"] =
                    $"{addedNewsCount} yeni haber başarıyla kaydedildi.";
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "{RssSourceId} kaynağından haberler alınamadı.", id);
                TempData["ErrorMessage"] = "Haberler alınamadı. RSS kaynağını kontrol edip tekrar deneyiniz.";
            }

            return RedirectToAction(nameof(Index));
        }
        // Kullanıcının onayladığı RSS kaynağını veritabanından siler.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var rssSource = await _context.RssSources.FindAsync(id);

            if (rssSource == null)
            {
                return NotFound();
            }

            _context.RssSources.Remove(rssSource);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            RssSource rssSource,
            CancellationToken cancellationToken)
        {
            if (id != rssSource.Id)
            {
                return NotFound();
            }

            if (!ModelState.IsValid)
            {
                return View(rssSource);
            }

            rssSource.Url = rssSource.Url.Trim();
            try
            {
                await _rssService.ValidateFeedUrlAsync(rssSource.Url, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                ModelState.AddModelError(nameof(rssSource.Url), exception.Message);
                return View(rssSource);
            }

            var existingRssSource = await _context.RssSources.FindAsync(id);

            if (existingRssSource == null)
            {
                return NotFound();
            }

            existingRssSource.Name = rssSource.Name;
            existingRssSource.Url = rssSource.Url;
            existingRssSource.IsActive = rssSource.IsActive;

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}
