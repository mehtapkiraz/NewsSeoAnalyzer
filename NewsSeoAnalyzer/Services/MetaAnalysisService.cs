using System.Net;
using HtmlAgilityPack;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // HTML head bölümündeki title, description, canonical, robots, OG ve Twitter etiketlerini inceler.
    public class MetaAnalysisService
    {
        private readonly IWebPageDownloader _pageDownloader;

        public MetaAnalysisService(HttpClient httpClient)
        {
            _pageDownloader = new WebPageDownloader(httpClient);
        }

        // Sayfayı güvenli indirme servisiyle getirir ve HTML analizine aktarır.
        public async Task<MetaAnalysisResult> AnalyzeAsync(
            string pageUrl,
            string? newsTitle,
            string? newsDescription,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pageUrl))
            {
                throw new Exception(
                    "Meta analizi için haber URL adresi bulunamadı.");
            }

            var downloadedPage = await _pageDownloader.DownloadPageAsync(
                pageUrl, cancellationToken: cancellationToken);

            return AnalyzeHtml(
                pageUrl,
                downloadedPage.Content,
                newsTitle,
                newsDescription,
                downloadedPage);
        }

        // İndirilmiş HTML'i alt kontrol metotlarına dağıtıp ortak puan ve öneri sonucunu oluşturur.
        public MetaAnalysisResult AnalyzeHtml(
            string pageUrl,
            string html,
            string? newsTitle,
            string? newsDescription,
            DownloadedPage? downloadedPage = null)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                throw new Exception(
                    "Meta analizi için HTML içeriği bulunamadı.");
            }

            var result = new MetaAnalysisResult();

            var document = new HtmlDocument();
            document.LoadHtml(html);

            AnalyzeTitle(
                document,
                newsTitle,
                result);

            AnalyzeMetaDescription(
                document,
                newsDescription,
                result);

            AnalyzeCanonical(
                document,
                pageUrl,
                result);

            AnalyzeRobots(
                document,
                result);

            AnalyzeCharset(
                document,
                result);

            AnalyzeViewport(
                document,
                result);

            AnalyzeOpenGraph(
                document,
                pageUrl,
                result);

            AnalyzeTwitterCard(
                document,
                result);

            AnalyzeDuplicateMetaTags(
                document,
                result);

            AnalyzeEmptyMetaTags(
                document,
                result);

            AnalyzeAdditionalHeadSignals(document, result);

            AnalyzeHttpResponse(pageUrl, downloadedPage, result);

            result.Score = Math.Min(
                result.Score,
                result.MaximumScore);

            return result;
        }

        private static void AnalyzeHttpResponse(
            string requestedUrl,
            DownloadedPage? downloadedPage,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add("── HTTP VE İNDEKSLEME BAŞLIKLARI ──");

            if (downloadedPage == null)
            {
                AddInformation(result,
                    "HTTP yanıt başlıkları bu analiz girdisinde bulunmadığından X-Robots-Tag kontrol edilemedi.");
                return;
            }

            result.FinalUrl = downloadedPage.FinalUri.AbsoluteUri;
            result.HttpStatusCode = (int)downloadedPage.StatusCode;
            result.XRobotsTags = downloadedPage.XRobotsTags.ToList();

            AddSuccess(result,
                $"Sayfa HTTP {(int)downloadedPage.StatusCode} durum koduyla başarıyla indirildi.");

            if (!AreEquivalentUrls(requestedUrl, result.FinalUrl))
            {
                AddInformation(result,
                    $"İstek yönlendirme sonrasında farklı bir URL'de tamamlandı: {result.FinalUrl}");
            }

            if (result.XRobotsTags.Count == 0)
            {
                AddInformation(result, "X-Robots-Tag HTTP başlığı bulunmamaktadır.");
                return;
            }

            var combinedRules = string.Join(", ", result.XRobotsTags);
            if (combinedRules.Contains("noindex", StringComparison.OrdinalIgnoreCase))
            {
                AddError(result,
                    "X-Robots-Tag başlığı noindex içeriyor; haber dizine alınmayabilir.");
            }
            else
            {
                AddSuccess(result,
                    "X-Robots-Tag başlığı noindex kuralı içermemektedir.");
            }
        }

        // Title etiketinin varlığını, tekrarını, uzunluğunu ve görünen başlıkla uyumunu denetler.
        private static void AnalyzeTitle(
            HtmlDocument document,
            string? newsTitle,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add(
                "── TITLE, DESCRIPTION VE HEAD ANALİZİ ──");

            var titleNodes = document.DocumentNode
                .SelectNodes("//head/title");

            if (titleNodes == null ||
                titleNodes.Count == 0)
            {
                AddError(
    result,
    "Sayfada title etiketi bulunamadı.");

                return;
            }

            if (titleNodes.Count > 1)
            {
                AddError(
    result,
    $"Sayfada {titleNodes.Count} adet title etiketi bulundu. " +
    "Yalnızca bir title etiketi kullanılmalıdır.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Sayfada yalnızca bir title etiketi bulunmaktadır.");
            }

            var pageTitle = WebUtility.HtmlDecode(
                titleNodes[0].InnerText).Trim();

            result.PageTitle = pageTitle;

            if (string.IsNullOrWhiteSpace(pageTitle))
            {
                AddError(
    result,
    "Title etiketi bulunmaktadır ancak içeriği boştur.");

                return;
            }

            result.Score += 1;

            AddSuccess(
    result,
    "Title etiketi boş değildir.");

            if (pageTitle.Length >= 30 &&
                pageTitle.Length <= 70)
            {
                result.Score += 1;

                AddSuccess(
    result,
    $"Gerçek sayfa title uzunluğu uygundur: " +
    $"{pageTitle.Length} karakter.");
            }
            else
            {
                AddWarning(
    result,
                $"Gerçek sayfa title uzunluğu {pageTitle.Length} karakterdir. " +
    "30-70 karakter pratik hedef aralığının dışında; Google sabit bir karakter sınırı uygulamaz.");
            }

            if (!string.IsNullOrWhiteSpace(newsTitle))
            {
                var similarity = CalculateTextSimilarity(
                    pageTitle,
                    newsTitle);

                if (similarity >= 0.50)
                {
                    result.Score += 1;

                    AddSuccess(
    result,
    "Sayfa title etiketi haber başlığıyla uyumludur.");
                }
                else
                {
                    AddWarning(
    result,
    "Sayfa title etiketi ile haber başlığı arasındaki uyum zayıftır.");
                }
            }
        }

        // Meta description'ın varlığını, uzunluğunu, tekrarını ve görünür spotla uyumunu denetler.
        private static void AnalyzeMetaDescription(
            HtmlDocument document,
            string? newsDescription,
            MetaAnalysisResult result)
        {
            var descriptionNodes = document.DocumentNode
                .SelectNodes(
                    "//meta[" +
                    "translate(@name," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')" +
                    "='description']");

            if (descriptionNodes == null ||
                descriptionNodes.Count == 0)
            {
                AddError(
    result,
    "Meta description etiketi bulunamadı.");

                return;
            }

            if (descriptionNodes.Count > 1)
            {
                AddError(
    result,
    $"Sayfada {descriptionNodes.Count} adet meta description bulundu. " +
    "Yalnızca bir adet kullanılmalıdır.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Yalnızca bir meta description etiketi bulunmaktadır.");
            }

            var metaDescription = descriptionNodes[0]
                .GetAttributeValue(
                    "content",
                    string.Empty)
                .Trim();

            result.MetaDescription = metaDescription;

            if (string.IsNullOrWhiteSpace(metaDescription))
            {
                AddError(
    result,
    "Meta description etiketi bulunmaktadır ancak içeriği boştur."); ;

                return;
            }

            result.Score += 1;

            AddSuccess(
    result,
    "Meta description içeriği boş değildir.");

            if (metaDescription.Length >= 120 &&
                metaDescription.Length <= 170)
            {
                result.Score += 1;

                AddSuccess(
    result,
    $"Meta description uzunluğu uygundur: " +
    $"{metaDescription.Length} karakter.");
            }
            else
            {
                AddWarning(
    result,
                $"Meta description uzunluğu {metaDescription.Length} karakterdir. " +
    "120-170 karakter pratik hedef aralığının dışında; Google sabit bir karakter sınırı uygulamaz.");
            }

            if (!string.IsNullOrWhiteSpace(newsDescription))
            {
                var similarity = CalculateTextSimilarity(
                    metaDescription,
                    newsDescription);

                if (similarity >= 0.30)
                {
                    result.Score += 1;

                    AddSuccess(
    result,
    "Meta description ile haber spotu uyumludur.");
                }
                else
                {
                    AddWarning(
    result,
    "Meta description ile haber spotu arasındaki uyum zayıftır.");
                }
            }
        }

        // Canonical adresin tek, geçerli ve analiz edilen sayfayla tutarlı olmasını kontrol eder.
        private static void AnalyzeCanonical(
            HtmlDocument document,
            string pageUrl,
            MetaAnalysisResult result)
        {
            var canonicalNodes = document.DocumentNode
                .SelectNodes("//link[@rel]")?
                .Where(node => node
                    .GetAttributeValue("rel", string.Empty)
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Contains("canonical", StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (canonicalNodes == null ||
                canonicalNodes.Count == 0)
            {
                AddError(
    result,
    "Canonical etiketi bulunamadı.");

                return;
            }

            if (canonicalNodes.Count > 1)
            {
                AddError(
    result,
    $"Sayfada {canonicalNodes.Count} adet canonical etiketi bulundu. " +
    "Yalnızca bir canonical etiketi kullanılmalıdır.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Yalnızca bir canonical etiketi bulunmaktadır.");
            }

            var canonicalUrl = canonicalNodes[0]
                .GetAttributeValue(
                    "href",
                    string.Empty)
                .Trim();

            result.CanonicalUrl = canonicalUrl;

            if (!IsValidHttpUrl(canonicalUrl))
            {
                AddError(
    result,
    "Canonical adresi geçerli bir HTTP/HTTPS URL değildir.");

                return;
            }

            result.Score += 1;

            AddSuccess(
    result,
    "Canonical adresi geçerli bir URL'dir.");

            if (AreEquivalentUrls(
                    canonicalUrl,
                    pageUrl))
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Canonical adresi haber URL adresiyle uyumludur.");
            }
            else
            {
                AddWarning(
    result,
    "Canonical adresi haber URL adresinden farklıdır. " +
    "Bu durum bilinçli değilse düzeltilmelidir.");
            }
        }

        // Robots, googlebot ve HTTP X-Robots-Tag yönergelerindeki indeksleme engellerini inceler.
        private static void AnalyzeRobots(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            var robotsNodes = document.DocumentNode
                .SelectNodes("//meta")?
                .Where(node =>
                {
                    var name = node.GetAttributeValue("name", string.Empty);
                    return name.Equals("robots", StringComparison.OrdinalIgnoreCase) ||
                           name.Equals("googlebot", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            if (robotsNodes == null ||
                robotsNodes.Count == 0)
            {
                result.Score += 1;

                AddInformation(
    result,
    "Robots meta etiketi bulunmamaktadır; " +
    "sayfa varsayılan olarak index ve follow davranışı gösterebilir.");

                return;
            }

            var robotsContents = robotsNodes
                .Select(node => node.GetAttributeValue("content", string.Empty).Trim())
                .Where(content => !string.IsNullOrWhiteSpace(content))
                .ToList();

            var robotsContent = string.Join(", ", robotsContents);

            result.RobotsContent = robotsContent;

            if (robotsContents.Count == 0)
            {
                AddWarning(
    result,
    "Robots meta etiketi bulunmaktadır ancak içeriği boştur.");

                return;
            }

            if (robotsContent.Contains(
                    "noindex",
                    StringComparison.OrdinalIgnoreCase))
            {
                AddError(
    result,
    "Robots etiketi noindex içeriyor. " +
    "Haber arama motoru dizinine alınmayabilir.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Robots etiketi noindex içermemektedir.");
            }

            if (robotsContent.Contains(
                    "nofollow",
                    StringComparison.OrdinalIgnoreCase))
            {
                AddWarning(
    result,
    "Robots etiketi nofollow içeriyor. " +
    "Sayfadaki bağlantılar takip edilmeyebilir.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Robots etiketi nofollow içermemektedir.");
            }
        }

        private static void AnalyzeCharset(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            var charsetNode = document.DocumentNode
                .SelectSingleNode("//meta[@charset]");

            if (charsetNode != null)
            {
                result.Charset = charsetNode
                    .GetAttributeValue(
                        "charset",
                        string.Empty)
                    .Trim();

                if (string.Equals(result.Charset, "utf-8", StringComparison.OrdinalIgnoreCase))
                {
                    result.Score += 1;
                    AddSuccess(result, "Charset UTF-8 olarak tanımlanmıştır.");
                }
                else
                {
                    AddWarning(result,
                        $"Charset {result.Charset} olarak tanımlanmıştır; UTF-8 kullanılması önerilir.");
                }

                return;
            }

            var contentTypeNode = document.DocumentNode
                .SelectSingleNode(
                    "//meta[" +
                    "translate(@http-equiv," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')" +
                    "='content-type']");

            if (contentTypeNode != null)
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Charset bilgisi content-type meta etiketi üzerinden tanımlanmıştır.");
            }
            else
            {
                AddError(
    result,
    "Charset bilgisi bulunamadı.");
            }
        }

        private static void AnalyzeViewport(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            var viewportNodes = document.DocumentNode
                .SelectNodes(
                    "//meta[" +
                    "translate(@name," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')" +
                    "='viewport']");

            if (viewportNodes == null ||
                viewportNodes.Count == 0)
            {
                AddError(
    result,
    "Viewport meta etiketi bulunamadı. " +
    "Mobil uyumluluk olumsuz etkilenebilir.");

                return;
            }

            if (viewportNodes.Count > 1)
            {
                AddWarning(
    result,
    $"Sayfada {viewportNodes.Count} adet viewport etiketi bulundu. " +
    "Yalnızca bir adet kullanılmalıdır.");
            }

            var viewportContent = viewportNodes[0]
                .GetAttributeValue(
                    "content",
                    string.Empty)
                .Trim();

            result.ViewportContent = viewportContent;

            if (string.IsNullOrWhiteSpace(viewportContent))
            {
                AddError(
    result,
    "Viewport etiketi bulunmaktadır ancak içeriği boştur.");

                return;
            }

            result.Score += 1;

            AddInformation(
    result,
    "Viewport meta etiketi bulunmaktadır.");

            if (viewportContent.Contains(
                    "width=device-width",
                    StringComparison.OrdinalIgnoreCase))
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Viewport içerisinde width=device-width kullanılmıştır.");
            }
            else
            {
                AddWarning(
    result,
    "Viewport içerisinde width=device-width bulunamadı.");
            }
        }

        // Sosyal paylaşım için gerekli Open Graph alanlarını ve değerlerini kontrol eder.
        private static void AnalyzeOpenGraph(
            HtmlDocument document,
            string pageUrl,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add(
                "── OPEN GRAPH ANALİZİ ──");

            var requiredTags = new[]
            {
                "og:title",
                "og:description",
                "og:image",
                "og:url",
                "og:type"
            };

            foreach (var tagName in requiredTags)
            {
                var nodes = FindMetaByProperty(
                    document,
                    tagName);

                if (nodes.Count == 0)
                {
                    AddWarning(
    result,
    $"{tagName} etiketi bulunamadı. Bu alan sosyal paylaşım görünümü için önerilir.");

                    result.OpenGraphTags[tagName] = null;

                    continue;
                }

                if (nodes.Count > 1 &&
                    !tagName.Equals("og:image", StringComparison.OrdinalIgnoreCase))
                {
                    AddWarning(
    result,
    $"{tagName} etiketi {nodes.Count} kez tekrar ediyor.");
                }

                var content = nodes[0]
                    .GetAttributeValue(
                        "content",
                        string.Empty)
                    .Trim();

                result.OpenGraphTags[tagName] = content;

                if (string.IsNullOrWhiteSpace(content))
                {
                    AddError(
    result,
    $"{tagName} etiketi bulunmaktadır ancak içeriği boştur.");

                    continue;
                }

                result.Score += 1;

                AddSuccess(
    result,
    $"{tagName} etiketi bulunmaktadır ve içeriği doludur.");
            }

            if (result.OpenGraphTags.TryGetValue(
                    "og:url",
                    out var ogUrl) &&
                !string.IsNullOrWhiteSpace(ogUrl))
            {
                if (AreEquivalentUrls(
                        ogUrl,
                        pageUrl))
                {
                    result.Score += 1;

                    AddSuccess(
    result,
    "og:url haber URL adresiyle uyumludur.");
                }
                else
                {
                    AddWarning(
    result,
    "og:url haber URL adresinden farklıdır.");
                }
            }

            if (result.OpenGraphTags.TryGetValue(
                    "og:image",
                    out var ogImage) &&
                !string.IsNullOrWhiteSpace(ogImage) &&
                IsValidHttpUrl(ogImage))
            {
                result.Score += 1;

                AddSuccess(
    result,
    "og:image geçerli bir HTTP/HTTPS adresidir.");
            }
            else if (!string.IsNullOrWhiteSpace(ogImage))
            {
                AddError(
                    result,
                    "og:image geçerli bir HTTP/HTTPS adresi değildir.");
            }
        }

        // Twitter/X kart etiketlerinin eksik veya hatalı olup olmadığını denetler.
        private static void AnalyzeTwitterCard(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add(
                "── TWITTER CARD ANALİZİ ──");

            var requiredTags = new[]
            {
                "twitter:card",
                "twitter:title",
                "twitter:description",
                "twitter:image"
            };

            foreach (var tagName in requiredTags)
            {
                var nodes = FindMetaByNameOrProperty(
                    document,
                    tagName);

                if (nodes.Count == 0)
                {
                    AddWarning(
    result,
    $"{tagName} etiketi bulunamadı.");

                    result.TwitterTags[tagName] = null;

                    continue;
                }

                if (nodes.Count > 1)
                {
                    AddWarning(
    result,
    $"{tagName} etiketi {nodes.Count} kez tekrar ediyor.");
                }

                var content = nodes[0]
                    .GetAttributeValue(
                        "content",
                        string.Empty)
                    .Trim();

                result.TwitterTags[tagName] = content;

                if (string.IsNullOrWhiteSpace(content))
                {
                    AddError(
    result,
    $"{tagName} etiketi bulunmaktadır ancak içeriği boştur.");

                    continue;
                }

                result.Score += 1;

                AddSuccess(
    result,
    $"{tagName} etiketi bulunmaktadır ve içeriği doludur.");
            }
            if (result.TwitterTags.TryGetValue(
         "twitter:card",
         out var twitterCard) &&
     !string.IsNullOrWhiteSpace(twitterCard))
            {
                var validCardTypes = new[]
                {
        "summary",
        "summary_large_image",
        "app",
        "player"
    };

                if (validCardTypes.Contains(
                        twitterCard,
                        StringComparer.OrdinalIgnoreCase))
                {
                    AddSuccess(
                        result,
                        $"twitter:card değeri geçerlidir: {twitterCard}.");
                }
                else
                {
                    AddWarning(
                        result,
                        $"twitter:card değeri standart türlerden biri değildir: " +
                        $"{twitterCard}.");
                }
            }
        }

        private static void AnalyzeDuplicateMetaTags(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add(
                "── TEKRARLANAN META ETİKETLERİ ──");

            var metaNodes = document.DocumentNode
                .SelectNodes("//meta");

            if (metaNodes == null)
            {
                AddError(
    result,
    "Sayfada meta etiketi bulunamadı.");

                return;
            }

            var duplicateGroups = metaNodes
                .Select(node => new
                {
                    Name = node.GetAttributeValue(
                        "name",
                        string.Empty),

                    Property = node.GetAttributeValue(
                        "property",
                        string.Empty),

                    HttpEquiv = node.GetAttributeValue(
                        "http-equiv",
                        string.Empty)
                })
                .Select(x =>
                    !string.IsNullOrWhiteSpace(x.Name)
                        ? $"name:{x.Name.ToLowerInvariant()}"
                        : !string.IsNullOrWhiteSpace(x.Property)
                            ? $"property:{x.Property.ToLowerInvariant()}"
                            : !string.IsNullOrWhiteSpace(x.HttpEquiv)
                                ? $"http-equiv:{x.HttpEquiv.ToLowerInvariant()}"
                                : string.Empty)
                .Where(x =>
                    !string.IsNullOrWhiteSpace(x))
                .GroupBy(x => x)
                .Where(x =>
                    x.Count() > 1 &&
                    !x.Key.Equals("name:robots", StringComparison.OrdinalIgnoreCase) &&
                    !x.Key.Equals("name:googlebot", StringComparison.OrdinalIgnoreCase) &&
                    !x.Key.Equals("property:og:image", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (duplicateGroups.Count == 0)
            {
                result.Score += 1;

                AddSuccess(
    result,
    "Tekrarlanan meta etiketi bulunmamaktadır.");
            }
            else
            {
                foreach (var duplicateGroup in duplicateGroups)
                {
                    AddWarning(
    result,
    $"{duplicateGroup.Key} etiketi " +
    $"{duplicateGroup.Count()} kez kullanılmıştır.");
                }
            }
        }

        private static void AnalyzeEmptyMetaTags(
            HtmlDocument document,
            MetaAnalysisResult result)
        {
            result.Recommendations.Add(
                "── BOŞ META ETİKETLERİ ──");

            var metaNodes = document.DocumentNode
                .SelectNodes("//meta");

            if (metaNodes == null)
            {
                return;
            }

            var emptyMetaTags = new List<string>();

            foreach (var metaNode in metaNodes)
            {
                var name = metaNode.GetAttributeValue(
                    "name",
                    string.Empty);

                var property = metaNode.GetAttributeValue(
                    "property",
                    string.Empty);

                var identifier =
                    !string.IsNullOrWhiteSpace(name)
                        ? name
                        : property;

                if (string.IsNullOrWhiteSpace(identifier))
                {
                    continue;
                }

                var content = metaNode.GetAttributeValue(
                    "content",
                    string.Empty);

                if (string.IsNullOrWhiteSpace(content))
                {
                    emptyMetaTags.Add(identifier);
                }
            }

            if (emptyMetaTags.Count == 0)
            {
                result.Score += 1;

                AddSuccess(
    result,
    "İçeriği boş olan meta etiketi bulunmamaktadır.");
            }
            else
            {
                foreach (var emptyTag in emptyMetaTags
                             .Distinct(
                                 StringComparer.OrdinalIgnoreCase))
                {
                    AddError(
    result,
    $"{emptyTag} meta etiketi boş içerikle kullanılmıştır.");
                }
            }
        }

        private static void AnalyzeAdditionalHeadSignals(HtmlDocument document, MetaAnalysisResult result)
        {
            result.Recommendations.Add("── DİĞER HEAD SİNYALLERİ ──");
            var keywords = document.DocumentNode.SelectSingleNode("//meta[translate(@name,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='keywords']");
            if (keywords != null)
                AddInformation(result, "meta keywords etiketi mevcut; Google Search bu etiketi sıralama veya indeksleme sinyali olarak kullanmaz, kaldırılabilir.");
            else
                AddSuccess(result, "Google tarafından desteklenmeyen meta keywords etiketi kullanılmıyor.");

            var refresh = document.DocumentNode.SelectSingleNode("//meta[translate(@http-equiv,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='refresh']");
            if (refresh != null)
                AddWarning(result, "Meta refresh bulundu; yönlendirme gerekiyorsa sunucu tarafında kalıcı/geçici HTTP yönlendirmesi kullanın.");

            var hreflangs = document.DocumentNode.SelectNodes("//link[contains(translate(@rel,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz'),'alternate') and @hreflang]")?.ToList() ?? new();
            foreach (var link in hreflangs)
            {
                var href = link.GetAttributeValue("href", "");
                var language = link.GetAttributeValue("hreflang", "");
                if (string.IsNullOrWhiteSpace(language) || !IsValidHttpUrl(href))
                    AddWarning(result, $"Geçersiz hreflang alternatifi bulundu: dil='{language}', URL='{href}'.");
            }
            if (hreflangs.Count > 0 && hreflangs.All(x => IsValidHttpUrl(x.GetAttributeValue("href", ""))))
                AddSuccess(result, $"{hreflangs.Count} hreflang alternatifi geçerli mutlak URL kullanıyor.");

            var baseTag = document.DocumentNode.SelectNodes("//base")?.ToList() ?? new();
            if (baseTag.Count > 1) AddWarning(result, "Birden fazla base etiketi bulundu; URL çözümlemesi belirsizleşebilir.");

            var titleOutsideHead = document.DocumentNode.SelectNodes("//body//title")?.Count ?? 0;
            var metaOutsideHead = document.DocumentNode.SelectNodes("//body//meta")?.Count ?? 0;
            if (titleOutsideHead + metaOutsideHead > 0)
                AddError(result, $"Body içinde {titleOutsideHead} title ve {metaOutsideHead} meta etiketi bulundu; head yapısını geçerli HTML olacak şekilde düzeltin.");
        }

        private static List<HtmlNode> FindMetaByProperty(
            HtmlDocument document,
            string propertyValue)
        {
            return document.DocumentNode
                .SelectNodes("//meta")
                ?.Where(node =>
                    string.Equals(
                        node.GetAttributeValue(
                            "property",
                            string.Empty),
                        propertyValue,
                        StringComparison.OrdinalIgnoreCase))
                .ToList()
                ?? new List<HtmlNode>();
        }

        private static List<HtmlNode> FindMetaByNameOrProperty(
            HtmlDocument document,
            string tagValue)
        {
            return document.DocumentNode
                .SelectNodes("//meta")
                ?.Where(node =>
                    string.Equals(
                        node.GetAttributeValue(
                            "name",
                            string.Empty),
                        tagValue,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        node.GetAttributeValue(
                            "property",
                            string.Empty),
                        tagValue,
                        StringComparison.OrdinalIgnoreCase))
                .ToList()
                ?? new List<HtmlNode>();
        }

        private static double CalculateTextSimilarity(
            string firstText,
            string secondText)
        {
            var firstWords = GetWords(firstText);
            var secondWords = GetWords(secondText);

            if (firstWords.Count == 0 ||
                secondWords.Count == 0)
            {
                return 0;
            }

            var commonWordCount = firstWords
                .Intersect(secondWords)
                .Count();

            return commonWordCount /
                   (double)Math.Min(
                       firstWords.Count,
                       secondWords.Count);
        }

        private static HashSet<string> GetWords(
            string text)
        {
            return System.Text.RegularExpressions.Regex
                .Matches(
                    text.ToLowerInvariant(),
                    @"[\p{L}\p{N}]+")
                .Select(x => x.Value)
                .Where(x => x.Length > 2)
                .ToHashSet();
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

        private static bool AreEquivalentUrls(
            string firstUrl,
            string secondUrl)
        {
            if (!Uri.TryCreate(
                    firstUrl,
                    UriKind.Absolute,
                    out var firstUri) ||
                !Uri.TryCreate(
                    secondUrl,
                    UriKind.Absolute,
                    out var secondUri))
            {
                return false;
            }

            var normalizedFirstUrl = NewsUrlNormalizer.Normalize(firstUri.AbsoluteUri);
            var normalizedSecondUrl = NewsUrlNormalizer.Normalize(secondUri.AbsoluteUri);

            return string.Equals(
                normalizedFirstUrl,
                normalizedSecondUrl,
                StringComparison.OrdinalIgnoreCase);
        }
        private static void AddSuccess(
    MetaAnalysisResult result,
    string message)
        {
            result.Recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Success,
                    Message = message
                }.ToStorageString());
        }

        private static void AddInformation(
            MetaAnalysisResult result,
            string message)
        {
            result.Recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Information,
                    Message = message
                }.ToStorageString());
        }

        private static void AddWarning(
            MetaAnalysisResult result,
            string message)
        {
            result.Recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Warning,
                    Message = message
                }.ToStorageString());
        }

        private static void AddError(
            MetaAnalysisResult result,
            string message)
        {
            result.Recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Error,
                    Message = message
                }.ToStorageString());
        }
    }
}
