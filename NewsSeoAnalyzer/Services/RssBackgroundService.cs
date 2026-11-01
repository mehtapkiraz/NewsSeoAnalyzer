using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Uygulama açıkken aktif RSS kaynaklarını ayarlanan aralıklarla otomatik tarar.
    public sealed class RssBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<RssBackgroundService> _logger;
        private readonly RssAutomationOptions _options;

        public RssBackgroundService(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<RssBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _options = configuration.GetSection("RssAutomation").Get<RssAutomationOptions>() ?? new();
        }

        // İlk gecikmeden sonra taramayı başlatır ve kapanış sinyaline kadar tekrarlar.
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
            {
                _logger.LogInformation("Otomatik RSS taraması yapılandırmadan kapatılmış.");
                return;
            }

            var interval = TimeSpan.FromMinutes(Math.Max(1, _options.IntervalMinutes));
            var initialDelay = TimeSpan.FromSeconds(Math.Max(0, _options.InitialDelaySeconds));
            if (initialDelay > TimeSpan.Zero)
                await Task.Delay(initialDelay, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await FetchAllActiveSourcesAsync(stoppingToken);
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception,
                        "Otomatik RSS döngüsü başarısız oldu; 1 dakika sonra yeniden denenecek.");
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
            }
        }

        // Tek bozuk kaynağın tüm turu durdurmaması için kaynakları ayrı ayrı işler.
        internal async Task FetchAllActiveSourcesAsync(CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rssService = scope.ServiceProvider.GetRequiredService<RssService>();
            var sourceIds = await context.RssSources
                .AsNoTracking()
                .Where(source => source.IsActive)
                .OrderBy(source => source.Id)
                .Select(source => source.Id)
                .ToListAsync(cancellationToken);

            var totalAdded = 0;
            foreach (var sourceId in sourceIds)
            {
                try
                {
                    totalAdded += await rssService.FetchAndSaveNewsAsync(sourceId, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "RSS kaynağı {RssSourceId} otomatik taranırken hata oluştu.", sourceId);
                }
            }

            _logger.LogInformation(
                "Otomatik RSS taraması tamamlandı. Kaynak: {SourceCount}, eklenen haber: {AddedCount}, sonraki tarama: {NextRunMinutes} dakika.",
                sourceIds.Count, totalAdded, Math.Max(1, _options.IntervalMinutes));
        }
    }
}
