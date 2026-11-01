using System.Net;

namespace NewsSeoAnalyzer.Services
{
    // İndirilen HTML ile son URL ve HTTP durum kodunu birlikte taşır.
    public sealed record DownloadedPage(
        string Content,
        Uri FinalUri,
        HttpStatusCode StatusCode,
        string? ContentType,
        IReadOnlyList<string> XRobotsTags);

    // Sayfa indirme servisinin testlerde kolayca taklit edilebilmesini sağlayan sözleşmedir.
    public interface IWebPageDownloader
    {
        Task<DownloadedPage> DownloadPageAsync(
            string url,
            string resourceName = "Haber sayfası",
            CancellationToken cancellationToken = default);

        Task<string> DownloadAsync(
            string url,
            string resourceName = "Haber sayfası",
            CancellationToken cancellationToken = default);
    }

    // Haber sayfasını güvenli yönlendirme ve içerik boyutu sınırlarıyla indirir.
    public sealed class WebPageDownloader : IWebPageDownloader
    {
        private const long MaximumContentLength = 5 * 1024 * 1024;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
        private readonly HttpClient _httpClient;

        public WebPageDownloader(HttpClient httpClient) => _httpClient = httpClient;

        public async Task<string> DownloadAsync(
            string url,
            string resourceName = "Haber sayfası",
            CancellationToken cancellationToken = default) =>
            (await DownloadPageAsync(url, resourceName, cancellationToken)).Content;

        // Her yönlendirme hedefini yeniden doğrulayıp son sayfa bilgisini döndürür.
        public async Task<DownloadedPage> DownloadPageAsync(
            string url,
            string resourceName = "Haber sayfası",
            CancellationToken cancellationToken = default)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new WebPageDownloadException(
                    $"{resourceName} için geçerli bir HTTP/HTTPS URL bulunamadı.");
            }

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(RequestTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
                "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
            request.Headers.AcceptLanguage.ParseAdd("tr-TR,tr;q=0.9,en;q=0.8");
            request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9");

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeoutSource.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new WebPageDownloadException(
                    $"{resourceName} {RequestTimeout.TotalSeconds:0} saniye içinde yanıt vermedi.");
            }
            catch (HttpRequestException exception)
            {
                throw new WebPageDownloadException(
                    $"{resourceName} indirilirken bağlantı hatası oluştu.", exception);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new WebPageDownloadException(
                        $"{resourceName} okunamadı. HTTP kodu: {(int)response.StatusCode}",
                        response.StatusCode);
                }

                var contentType = response.Content.Headers.ContentType?.MediaType;
                if (contentType is not null &&
                    !contentType.Equals("text/html", StringComparison.OrdinalIgnoreCase) &&
                    !contentType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
                {
                    throw new WebPageDownloadException(
                        $"{resourceName} HTML yerine '{contentType}' içerik türü döndürdü.");
                }

                if (response.Content.Headers.ContentLength > MaximumContentLength)
                {
                    throw new WebPageDownloadException(
                        $"{resourceName} izin verilen 5 MB sınırını aşıyor.");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
                using var reader = new StreamReader(stream);
                var buffer = new char[8192];
                var content = new System.Text.StringBuilder();

                while (true)
                {
                    var readCount = await reader.ReadAsync(buffer.AsMemory(), timeoutSource.Token);
                    if (readCount == 0)
                    {
                        break;
                    }

                    content.Append(buffer, 0, readCount);
                    if (content.Length > MaximumContentLength)
                    {
                        throw new WebPageDownloadException(
                            $"{resourceName} izin verilen 5 MB sınırını aşıyor.");
                    }
                }

                if (string.IsNullOrWhiteSpace(content.ToString()))
                {
                    throw new WebPageDownloadException(
                        $"{resourceName} kaynağından boş içerik geldi.");
                }

                var finalUri = response.RequestMessage?.RequestUri ?? uri;
                var xRobotsTags = response.Headers.TryGetValues("X-Robots-Tag", out var values)
                    ? values.ToList()
                    : new List<string>();

                return new DownloadedPage(
                    content.ToString(),
                    finalUri,
                    response.StatusCode,
                    contentType,
                    xRobotsTags);
            }
        }
    }

    public class WebPageDownloadException : Exception
    {
        public HttpStatusCode? StatusCode { get; }

        public WebPageDownloadException(string message) : base(message) { }

        public WebPageDownloadException(string message, Exception innerException)
            : base(message, innerException) { }

        public WebPageDownloadException(string message, HttpStatusCode statusCode)
            : base(message) => StatusCode = statusCode;
    }
}
