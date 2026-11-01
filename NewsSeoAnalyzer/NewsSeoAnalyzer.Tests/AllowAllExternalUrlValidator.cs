using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Tests;

// Entegrasyon testlerinde gerçek DNS/SSRF kontrolünü devre dışı bırakan kontrollü test sahte nesnesidir.
internal sealed class AllowAllExternalUrlValidator : IExternalUrlValidator
{
    public Task<Uri> ValidateAsync(string? url, CancellationToken cancellationToken = default) =>
        Task.FromResult(new Uri(url!, UriKind.Absolute));
}
