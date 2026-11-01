using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // RSS XML'ini güvenli biçimde indirir, haber alanlarını ayrıştırır ve yeni kayıtları kaydeder.
    public class RssService
    {
        private readonly ApplicationDbContext _context;
        private readonly HttpClient _httpClient;
        private readonly IExternalUrlValidator _safeExternalUrlService;

        public RssService(
            ApplicationDbContext context,
            HttpClient httpClient,
            IExternalUrlValidator safeExternalUrlService)
        {
            _context = context;
            _httpClient = httpClient;
            _safeExternalUrlService = safeExternalUrlService;
        }

        // Girilen adresin yalnızca geçerli bir URL değil, gerçekten haber içeren RSS/Atom XML'i
        // olduğunu doğrular. Normal HTML ana sayfaları kaynak olarak kaydedilmez.
        public async Task ValidateFeedUrlAsync(
            string url,
            CancellationToken cancellationToken = default)
        {
            string content;
            try
            {
                content = await DownloadTextAsync(url, "RSS kaynağı", cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    "RSS adresine erişilemedi. Adresin açık ve geçerli bir RSS/Atom yayını olduğunu kontrol ediniz.",
                    exception);
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                throw new InvalidOperationException("RSS adresinden boş içerik geldi.");
            }

            XDocument document;
            try
            {
                document = XDocument.Parse(content);
            }
            catch (Exception exception) when (exception is System.Xml.XmlException)
            {
                throw new InvalidOperationException(
                    "Girilen adres geçerli bir RSS/Atom XML yayını değil. Haber sitesinin ana sayfası yerine RSS adresini giriniz.",
                    exception);
            }

            var rootName = document.Root?.Name.LocalName;
            var isRss = string.Equals(rootName, "rss", StringComparison.OrdinalIgnoreCase) &&
                        document.Descendants().Any(node =>
                            node.Name.LocalName.Equals("channel", StringComparison.OrdinalIgnoreCase)) &&
                        document.Descendants().Any(node =>
                            node.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase));
            var isAtom = string.Equals(rootName, "feed", StringComparison.OrdinalIgnoreCase) &&
                         document.Descendants().Any(node =>
                             node.Name.LocalName.Equals("entry", StringComparison.OrdinalIgnoreCase));

            if (!isRss && !isAtom)
            {
                throw new InvalidOperationException(
                    "Girilen adres haber içeren bir RSS/Atom kaynağı değil. Örneğin site ana sayfası yerine /rss/... biçimindeki yayın adresini giriniz.");
            }
        }

        // Tek kaynağın item öğelerini işler; aynı URL'leri atlayıp eklenen haber sayısını döndürür.
        public async Task<int> FetchAndSaveNewsAsync(
            int rssSourceId,
            CancellationToken cancellationToken = default)
        {
            var rssSource = await _context.RssSources
                .FirstOrDefaultAsync(x => x.Id == rssSourceId, cancellationToken);

            if (rssSource == null)
            {
                throw new Exception("RSS kaynağı bulunamadı.");
            }

            if (!rssSource.IsActive)
            {
                throw new Exception(
                    "Pasif RSS kaynaklarından haber çekilemez.");
            }

            var xmlContent = await DownloadTextAsync(
                rssSource.Url,
                "RSS kaynağı",
                cancellationToken);

            if (string.IsNullOrWhiteSpace(xmlContent))
            {
                throw new Exception(
                    "RSS kaynağından boş içerik geldi.");
            }

            var document = XDocument.Parse(xmlContent);

            // RSS 2.0 item ve Atom entry öğelerinin ikisini de haber adayı olarak kabul eder.
            var items = document
                .Descendants()
                .Where(x =>
                    x.Name.LocalName.Equals(
                        "item",
                        StringComparison.OrdinalIgnoreCase) ||
                    x.Name.LocalName.Equals(
                        "entry",
                        StringComparison.OrdinalIgnoreCase))
                .ToList();

            // URL'ler HashSet'e çevrilerek tekrar kontrolünün hızlı yapılması sağlanır.
            var knownNewsUrls = (await _context.News
                    .AsNoTracking()
                    .Where(news => news.NormalizedUrl != null)
                    .Select(news => news.NormalizedUrl!)
                    .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var addedNewsCount = 0;

            // Her RSS item öğesi tek bir haber adayı olarak sırayla değerlendirilir.
            foreach (var item in items)
            {
                var title = GetElementValue(
                    item,
                    "title");

                var url = GetElementValue(item, "link");
                if (string.IsNullOrWhiteSpace(url))
                {
                    url = item.Elements()
                        .FirstOrDefault(element =>
                            element.Name.LocalName.Equals("link", StringComparison.OrdinalIgnoreCase) &&
                            (string.IsNullOrWhiteSpace(element.Attribute("rel")?.Value) ||
                             element.Attribute("rel")?.Value == "alternate"))
                        ?.Attribute("href")?.Value ?? string.Empty;
                }

                var description = GetElementValue(
                    item,
                    "description");

                var publishDateText = GetElementValue(
                    item,
                    "pubDate");

                if (string.IsNullOrWhiteSpace(title) ||
                    string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                title = WebUtility
                    .HtmlDecode(title)
                    .Trim();

                url = WebUtility
                    .HtmlDecode(url)
                    .Trim();

                var normalizedUrl = NewsUrlNormalizer.Normalize(url);

                if (!knownNewsUrls.Add(normalizedUrl))
                {
                    continue;
                }

                url = normalizedUrl;

                description = WebUtility
                    .HtmlDecode(description)
                    .Trim();

                /*
                 * Önce RSS içindeki görsel alanlarına bakılır.
                 * Bulunamazsa gerçek haber sayfası açılarak
                 * og:image ve diğer görsel alanları kontrol edilir.
                 */
                var imageUrl = GetImageUrlFromRss(
                    item,
                    url);

                if (string.IsNullOrWhiteSpace(imageUrl))
                {
                    imageUrl = await GetImageUrlFromWebPageAsync(
                        url,
                        cancellationToken);
                }

                DateTime? publishDate = null;

                if (DateTimeOffset.TryParse(
                    publishDateText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces,
                    out var parsedDate))
                {
                    publishDate = parsedDate.LocalDateTime;
                }

                var news = new News
                {
                    Title = ShortenText(
                        title,
                        300) ?? title,

                    Description = ShortenText(
                        description,
                        1000),

                    Url = url,
                    NormalizedUrl = normalizedUrl,
                    ImageUrl = imageUrl,
                    PublishDate = publishDate,
                    CreatedDate = DateTime.Now,
                    RssSourceId = rssSource.Id
                };

                _context.News.Add(news);
                addedNewsCount++;
            }

            rssSource.LastReadDate = DateTime.Now;

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (IsUniqueUrlViolation(exception))
            {
                var addedEntries = _context.ChangeTracker
                    .Entries<News>()
                    .Where(entry => entry.State == EntityState.Added)
                    .ToList();
                var candidateUrls = addedEntries
                    .Select(entry => entry.Entity.NormalizedUrl)
                    .Where(url => url != null)
                    .Cast<string>()
                    .ToList();
                var persistedUrls = await _context.News
                    .AsNoTracking()
                    .Where(news => news.NormalizedUrl != null &&
                                   candidateUrls.Contains(news.NormalizedUrl))
                    .Select(news => news.NormalizedUrl!)
                    .ToListAsync(cancellationToken);
                var persistedSet = persistedUrls.ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in addedEntries.Where(entry =>
                             entry.Entity.NormalizedUrl != null &&
                             persistedSet.Contains(entry.Entity.NormalizedUrl)))
                {
                    entry.State = EntityState.Detached;
                    addedNewsCount--;
                }

                await _context.SaveChangesAsync(cancellationToken);
            }

            return addedNewsCount;
        }

        private static bool IsUniqueUrlViolation(DbUpdateException exception)
        {
            return exception.InnerException is SqlException sqlException &&
                   sqlException.Number is 2601 or 2627;
        }

        // Yönlendirmeleri doğrular, içeriği sınırlar ve özel ağlara giden SSRF isteklerini engeller.
        private async Task<string> DownloadTextAsync(
            string url,
            string resourceName,
            CancellationToken cancellationToken = default)
        {
            var currentUri = await _safeExternalUrlService.ValidateAsync(url, cancellationToken);

            for (var redirectCount = 0; redirectCount <= 5; redirectCount++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);

                request.Headers.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
                "AppleWebKit/537.36 (KHTML, like Gecko) " +
                "Chrome/120.0 Safari/537.36");

                request.Headers.AcceptLanguage.ParseAdd(
                "tr-TR,tr;q=0.9,en;q=0.8");

                request.Headers.Accept.ParseAdd(
                "text/html,application/xhtml+xml," +
                "application/xml;q=0.9,image/avif," +
                "image/webp,*/*;q=0.8");

                using var response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);

                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location != null)
                {
                    var redirectUri = response.Headers.Location.IsAbsoluteUri
                        ? response.Headers.Location
                        : new Uri(currentUri, response.Headers.Location);
                    currentUri = await _safeExternalUrlService.ValidateAsync(
                        redirectUri.AbsoluteUri, cancellationToken);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    throw new Exception($"{resourceName} okunamadı. HTTP kodu: {(int)response.StatusCode}");

                if (response.Content.Headers.ContentLength > 10 * 1024 * 1024)
                    throw new InvalidOperationException($"{resourceName} 10 MB güvenlik sınırını aşıyor.");

                return await response.Content.ReadAsStringAsync(cancellationToken);
            }

            throw new InvalidOperationException($"{resourceName} çok fazla yönlendirme döndürdü.");
        }

        private static string GetElementValue(
            XElement item,
            string elementName)
        {
            return item
                .Elements()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        elementName,
                        StringComparison.OrdinalIgnoreCase))
                ?.Value
                ?.Trim() ?? string.Empty;
        }

        // RSS içindeki media, enclosure ve HTML görsel adaylarından uygun adresi seçer.
        private static string? GetImageUrlFromRss(
            XElement item,
            string newsUrl)
        {
            /*
             * 1. enclosure
             */
            var enclosure = item
                .Descendants()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        "enclosure",
                        StringComparison.OrdinalIgnoreCase));

            var enclosureUrl = GetUrlAttribute(
                enclosure);

            var normalizedEnclosureUrl = NormalizeImageUrl(
                enclosureUrl,
                newsUrl);

            if (IsValidImageUrl(normalizedEnclosureUrl))
            {
                return normalizedEnclosureUrl;
            }

            /*
             * 2. media:content
             */
            var mediaContents = item
                .Descendants()
                .Where(x =>
                    x.Name.LocalName.Equals(
                        "content",
                        StringComparison.OrdinalIgnoreCase));

            foreach (var mediaContent in mediaContents)
            {
                var mediaType = mediaContent
                    .Attributes()
                    .FirstOrDefault(x =>
                        x.Name.LocalName.Equals(
                            "type",
                            StringComparison.OrdinalIgnoreCase))
                    ?.Value;

                var medium = mediaContent
                    .Attributes()
                    .FirstOrDefault(x =>
                        x.Name.LocalName.Equals(
                            "medium",
                            StringComparison.OrdinalIgnoreCase))
                    ?.Value;

                var mediaUrl = GetUrlAttribute(
                    mediaContent);

                var normalizedMediaUrl = NormalizeImageUrl(
                    mediaUrl,
                    newsUrl);

                var looksLikeImage =
                    string.IsNullOrWhiteSpace(mediaType) ||
                    mediaType.StartsWith(
                        "image/",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        medium,
                        "image",
                        StringComparison.OrdinalIgnoreCase);

                if (looksLikeImage &&
                    IsValidImageUrl(normalizedMediaUrl))
                {
                    return normalizedMediaUrl;
                }
            }

            /*
             * 3. media:thumbnail
             */
            var mediaThumbnail = item
                .Descendants()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        "thumbnail",
                        StringComparison.OrdinalIgnoreCase));

            var thumbnailUrl = GetUrlAttribute(
                mediaThumbnail);

            var normalizedThumbnailUrl = NormalizeImageUrl(
                thumbnailUrl,
                newsUrl);

            if (IsValidImageUrl(normalizedThumbnailUrl))
            {
                return normalizedThumbnailUrl;
            }

            /*
             * 4. image alanı
             */
            var imageElement = item
                .Descendants()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        "image",
                        StringComparison.OrdinalIgnoreCase));

            if (imageElement != null)
            {
                var imageElementUrl = GetUrlAttribute(
                    imageElement);

                if (string.IsNullOrWhiteSpace(imageElementUrl))
                {
                    imageElementUrl = imageElement
                        .Descendants()
                        .FirstOrDefault(x =>
                            x.Name.LocalName.Equals(
                                "url",
                                StringComparison.OrdinalIgnoreCase))
                        ?.Value;
                }

                var normalizedImageElementUrl = NormalizeImageUrl(
                    imageElementUrl,
                    newsUrl);

                if (IsValidImageUrl(
                        normalizedImageElementUrl))
                {
                    return normalizedImageElementUrl;
                }
            }

            /*
             * 5. description içindeki img
             */
            var description = GetElementValue(
                item,
                "description");

            var descriptionImageUrl = ExtractImageUrlFromHtml(
                description,
                newsUrl);

            if (IsValidImageUrl(descriptionImageUrl))
            {
                return descriptionImageUrl;
            }

            /*
             * 6. content:encoded içindeki img
             */
            var encodedContent = item
                .Descendants()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        "encoded",
                        StringComparison.OrdinalIgnoreCase))
                ?.Value;

            var contentImageUrl = ExtractImageUrlFromHtml(
                encodedContent,
                newsUrl);

            if (IsValidImageUrl(contentImageUrl))
            {
                return contentImageUrl;
            }

            return null;
        }

        // RSS görsel vermediyse sayfadaki OG, Twitter ve JSON-LD görsellerini arar.
        private async Task<string?> GetImageUrlFromWebPageAsync(
            string newsUrl,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var html = await DownloadTextAsync(
                    newsUrl,
                    "Haber sayfası",
                    cancellationToken);

                if (string.IsNullOrWhiteSpace(html))
                {
                    return null;
                }

                var document = new HtmlDocument();

                document.LoadHtml(html);

                /*
                 * 1. Open Graph ana görseli
                 */
                var ogImage = GetMetaContent(
                    document,
                    "property",
                    "og:image");

                var normalizedOgImage = NormalizeImageUrl(
                    ogImage,
                    newsUrl);

                if (IsValidImageUrl(normalizedOgImage))
                {
                    return normalizedOgImage;
                }

                /*
                 * Bazı sayfalarda og:image:url kullanılır.
                 */
                var ogImageUrl = GetMetaContent(
                    document,
                    "property",
                    "og:image:url");

                var normalizedOgImageUrl = NormalizeImageUrl(
                    ogImageUrl,
                    newsUrl);

                if (IsValidImageUrl(normalizedOgImageUrl))
                {
                    return normalizedOgImageUrl;
                }

                /*
                 * 2. Twitter görseli
                 */
                var twitterImage = GetMetaContent(
                    document,
                    "name",
                    "twitter:image");

                if (string.IsNullOrWhiteSpace(twitterImage))
                {
                    twitterImage = GetMetaContent(
                        document,
                        "property",
                        "twitter:image");
                }

                var normalizedTwitterImage = NormalizeImageUrl(
                    twitterImage,
                    newsUrl);

                if (IsValidImageUrl(normalizedTwitterImage))
                {
                    return normalizedTwitterImage;
                }

                /*
                 * 3. link rel="image_src"
                 */
                var imageSourceNode = document.DocumentNode
                    .SelectSingleNode(
                        "//link[" +
                        "translate(@rel," +
                        "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                        "'abcdefghijklmnopqrstuvwxyz')" +
                        "='image_src']");

                var imageSourceUrl = imageSourceNode?
                    .GetAttributeValue(
                        "href",
                        string.Empty);

                var normalizedImageSourceUrl = NormalizeImageUrl(
                    imageSourceUrl,
                    newsUrl);

                if (IsValidImageUrl(normalizedImageSourceUrl))
                {
                    return normalizedImageSourceUrl;
                }

                /*
                 * 4. JSON-LD içerisindeki image alanı
                 */
                var jsonLdImage = ExtractImageFromJsonLd(
                    document,
                    newsUrl);

                if (IsValidImageUrl(jsonLdImage))
                {
                    return jsonLdImage;
                }

                /*
                 * 5. article içerisindeki ilk uygun görsel
                 */
                var articleImages = document.DocumentNode
                    .SelectNodes(
                        "//article//img");

                var articleImageUrl = GetBestImageFromNodes(
                    articleImages,
                    newsUrl);

                if (IsValidImageUrl(articleImageUrl))
                {
                    return articleImageUrl;
                }

                /*
                 * 6. main içerisindeki ilk uygun görsel
                 */
                var mainImages = document.DocumentNode
                    .SelectNodes(
                        "//main//img");

                var mainImageUrl = GetBestImageFromNodes(
                    mainImages,
                    newsUrl);

                if (IsValidImageUrl(mainImageUrl))
                {
                    return mainImageUrl;
                }

                /*
                 * 7. Sayfadaki tüm img alanları
                 */
                var allImages = document.DocumentNode
                    .SelectNodes("//img");

                return GetBestImageFromNodes(
                    allImages,
                    newsUrl);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                /*
                 * Tek bir haber sayfası görseli alınamadığında
                 * bütün RSS okuma işleminin durmasını engeller.
                 */
                return null;
            }
        }

        private static string? GetMetaContent(
            HtmlDocument document,
            string attributeName,
            string attributeValue)
        {
            var xpath =
                $"//meta[translate(@{attributeName}," +
                "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                "'abcdefghijklmnopqrstuvwxyz')" +
                $"='{attributeValue.ToLowerInvariant()}']";

            var metaNode = document.DocumentNode
                .SelectSingleNode(xpath);

            return metaNode?.GetAttributeValue(
                "content",
                string.Empty);
        }

        private static string? ExtractImageFromJsonLd(
            HtmlDocument document,
            string newsUrl)
        {
            var jsonLdNodes = document.DocumentNode
                .SelectNodes(
                    "//script[@type='application/ld+json']");

            if (jsonLdNodes == null)
            {
                return null;
            }

            foreach (var jsonLdNode in jsonLdNodes)
            {
                var json = WebUtility.HtmlDecode(
                    jsonLdNode.InnerText);

                if (string.IsNullOrWhiteSpace(json))
                {
                    continue;
                }

                /*
                 * "image": "https://..."
                 */
                var directImageMatch = Regex.Match(
                    json,
                    @"""image""\s*:\s*""(?<url>https?:\\?/\\?/[^""]+)""",
                    RegexOptions.IgnoreCase);

                if (directImageMatch.Success)
                {
                    var imageUrl = directImageMatch
                        .Groups["url"]
                        .Value
                        .Replace("\\/", "/");

                    var normalizedImageUrl = NormalizeImageUrl(
                        imageUrl,
                        newsUrl);

                    if (IsValidImageUrl(normalizedImageUrl))
                    {
                        return normalizedImageUrl;
                    }
                }

                /*
                 * "url": "https://..."
                 * image nesnesi içindeki URL olasılığı
                 */
                var imageObjectMatch = Regex.Match(
                    json,
                    @"""image""\s*:\s*\{.*?""url""\s*:\s*""(?<url>[^""]+)""",
                    RegexOptions.IgnoreCase |
                    RegexOptions.Singleline);

                if (imageObjectMatch.Success)
                {
                    var imageUrl = imageObjectMatch
                        .Groups["url"]
                        .Value
                        .Replace("\\/", "/");

                    var normalizedImageUrl = NormalizeImageUrl(
                        imageUrl,
                        newsUrl);

                    if (IsValidImageUrl(normalizedImageUrl))
                    {
                        return normalizedImageUrl;
                    }
                }
            }

            return null;
        }

        private static string? GetBestImageFromNodes(
            HtmlNodeCollection? imageNodes,
            string newsUrl)
        {
            if (imageNodes == null)
            {
                return null;
            }

            foreach (var imageNode in imageNodes)
            {
                var imageUrl = GetImageAttribute(
                    imageNode);

                var normalizedImageUrl = NormalizeImageUrl(
                    imageUrl,
                    newsUrl);

                if (!IsValidImageUrl(normalizedImageUrl))
                {
                    continue;
                }

                if (IsProbablyUnwantedImage(
                        normalizedImageUrl!,
                        imageNode))
                {
                    continue;
                }

                return normalizedImageUrl;
            }

            return null;
        }

        private static string? GetImageAttribute(
            HtmlNode imageNode)
        {
            var attributeNames = new[]
            {
                "src",
                "data-src",
                "data-original",
                "data-lazy-src",
                "data-image",
                "data-url"
            };

            foreach (var attributeName in attributeNames)
            {
                var value = imageNode.GetAttributeValue(
                    attributeName,
                    string.Empty);

                if (!string.IsNullOrWhiteSpace(value) &&
                    !value.StartsWith(
                        "data:",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }

            var srcSet = imageNode.GetAttributeValue(
                "srcset",
                string.Empty);

            if (string.IsNullOrWhiteSpace(srcSet))
            {
                srcSet = imageNode.GetAttributeValue(
                    "data-srcset",
                    string.Empty);
            }

            return GetFirstImageFromSrcSet(srcSet);
        }

        private static string? GetFirstImageFromSrcSet(
            string? srcSet)
        {
            if (string.IsNullOrWhiteSpace(srcSet))
            {
                return null;
            }

            var candidates = srcSet
                .Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            /*
             * Genellikle srcset listesindeki son adres
             * daha büyük çözünürlüğe sahiptir.
             */
            var selectedCandidate = candidates
                .LastOrDefault();

            return selectedCandidate?
                .Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
        }

        private static bool IsProbablyUnwantedImage(
            string imageUrl,
            HtmlNode imageNode)
        {
            var lowerUrl = imageUrl.ToLowerInvariant();

            var unwantedUrlWords = new[]
            {
                "logo",
                "icon",
                "favicon",
                "sprite",
                "avatar",
                "banner",
                "advert",
                "reklam",
                "pixel",
                "tracking",
                "placeholder"
            };

            if (unwantedUrlWords.Any(lowerUrl.Contains))
            {
                return true;
            }

            var classValue = imageNode
                .GetAttributeValue(
                    "class",
                    string.Empty)
                .ToLowerInvariant();

            var altValue = imageNode
                .GetAttributeValue(
                    "alt",
                    string.Empty)
                .ToLowerInvariant();

            if (classValue.Contains("logo") ||
                classValue.Contains("icon") ||
                altValue.Contains("logo"))
            {
                return true;
            }

            var widthText = imageNode.GetAttributeValue(
                "width",
                "0");

            var heightText = imageNode.GetAttributeValue(
                "height",
                "0");

            _ = int.TryParse(
                widthText,
                out var width);

            _ = int.TryParse(
                heightText,
                out var height);

            /*
             * Çok küçük görseller ikon veya takip pikseli olabilir.
             */
            if ((width > 0 && width < 150) ||
                (height > 0 && height < 100))
            {
                return true;
            }

            return false;
        }

        private static string? GetUrlAttribute(
            XElement? element)
        {
            if (element == null)
            {
                return null;
            }

            return element
                .Attributes()
                .FirstOrDefault(x =>
                    x.Name.LocalName.Equals(
                        "url",
                        StringComparison.OrdinalIgnoreCase))
                ?.Value;
        }

        private static string? ExtractImageUrlFromHtml(
            string? html,
            string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return null;
            }

            html = WebUtility.HtmlDecode(html);

            var attributeNames = new[]
            {
                "src",
                "data-src",
                "data-original",
                "data-lazy-src"
            };

            foreach (var attributeName in attributeNames)
            {
                var match = Regex.Match(
                    html,
                    $@"<img\b[^>]*?\b{attributeName}\s*=\s*" +
                    @"[""'](?<url>[^""']+)[""']",
                    RegexOptions.IgnoreCase);

                if (!match.Success)
                {
                    continue;
                }

                var imageUrl = NormalizeImageUrl(
                    match.Groups["url"].Value,
                    baseUrl);

                if (IsValidImageUrl(imageUrl))
                {
                    return imageUrl;
                }
            }

            var srcSetMatch = Regex.Match(
                html,
                @"<img\b[^>]*?\bsrcset\s*=\s*[""']" +
                @"(?<url>[^""']+)[""']",
                RegexOptions.IgnoreCase);

            if (srcSetMatch.Success)
            {
                var imageUrl = GetFirstImageFromSrcSet(
                    srcSetMatch.Groups["url"].Value);

                return NormalizeImageUrl(
                    imageUrl,
                    baseUrl);
            }

            return null;
        }

        private static string? NormalizeImageUrl(
            string? imageUrl,
            string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                return null;
            }

            imageUrl = WebUtility
                .HtmlDecode(imageUrl)
                .Trim()
                .Replace("\\/", "/");

            if (imageUrl.StartsWith(
                    "data:",
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (imageUrl.StartsWith("//"))
            {
                return "https:" + imageUrl;
            }

            if (Uri.TryCreate(
                    imageUrl,
                    UriKind.Absolute,
                    out var absoluteUri))
            {
                return absoluteUri.ToString();
            }

            if (!Uri.TryCreate(
                    baseUrl,
                    UriKind.Absolute,
                    out var baseUri))
            {
                return null;
            }

            return Uri.TryCreate(
                    baseUri,
                    imageUrl,
                    out var combinedUri)
                ? combinedUri.ToString()
                : null;
        }

        private static bool IsValidImageUrl(
            string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                return false;
            }

            return Uri.TryCreate(
                       imageUrl,
                       UriKind.Absolute,
                       out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp ||
                    uri.Scheme == Uri.UriSchemeHttps);
        }

        private static string? ShortenText(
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

            return text.Substring(
                0,
                maximumLength);
        }
    }
}
