using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Otomatik taramanın aktif kaynakları işlemesini ve hatalı kaynakta devam etmesini doğrular.
public class RssBackgroundServiceTests
{
    [Fact]
    public async Task FetchAllActiveSourcesAsync_ProcessesOnlyActiveSources()
    {
        const string rss = """
            <rss><channel><item><title>Otomatik haber</title>
            <link>https://example.com/otomatik</link><description>Test</description>
            <enclosure url="https://example.com/image.jpg" type="image/jpeg" />
            </item></channel></rss>
            """;
        var services = new ServiceCollection();
        var databaseRoot = new InMemoryDatabaseRoot();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(databaseName, databaseRoot));
        var client = new HttpClient(new StaticRssHandler(rss));
        services.AddScoped(provider => new RssService(
            provider.GetRequiredService<ApplicationDbContext>(), client,
            new AllowAllExternalUrlValidator()));
        await using var provider = services.BuildServiceProvider();

        await using (var seedScope = provider.CreateAsyncScope())
        {
            var context = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.RssSources.AddRange(
                new RssSource { Name = "Aktif", Url = "https://example.com/active.xml", IsActive = true },
                new RssSource { Name = "Pasif", Url = "https://example.com/inactive.xml", IsActive = false });
            await context.SaveChangesAsync();
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["RssAutomation:IntervalMinutes"] = "30" }).Build();
        var logger = new CapturingLogger();
        var backgroundService = new RssBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(), configuration,
            logger);

        await backgroundService.FetchAllActiveSourcesAsync(CancellationToken.None);

        await using var assertionScope = provider.CreateAsyncScope();
        var assertionContext = assertionScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(logger.Errors.Count == 0, string.Join(Environment.NewLine, logger.Errors));
        Assert.Single(await assertionContext.News.ToListAsync());
        Assert.NotNull((await assertionContext.RssSources.SingleAsync(x => x.IsActive)).LastReadDate);
        Assert.Null((await assertionContext.RssSources.SingleAsync(x => !x.IsActive)).LastReadDate);
    }

    private sealed class StaticRssHandler(string rss) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(rss),
                RequestMessage = request
            });
    }

    private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger<RssBackgroundService>
    {
        public List<string> Errors { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= Microsoft.Extensions.Logging.LogLevel.Error)
                Errors.Add(formatter(state, exception) + " " + exception);
        }
    }
}
