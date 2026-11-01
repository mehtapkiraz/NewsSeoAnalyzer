using System.Net;
using System.Text.Json;
using HtmlAgilityPack;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // JSON-LD içindeki NewsArticle/Article şemalarını bulur, doğrular ve puanlar.
    public class StructuredDataAnalysisService
    {
        private readonly IWebPageDownloader _pageDownloader;

        private static readonly string[] ArticleTypes =
        {
            "NewsArticle",
            "Article",
            "BlogPosting",
            "LiveBlogPosting",
            "ReportageNewsArticle",
            "AnalysisNewsArticle",
            "BackgroundNewsArticle",
            "OpinionNewsArticle",
            "ReviewNewsArticle"
        };

        public StructuredDataAnalysisService(
            HttpClient httpClient)
        {
            _pageDownloader = new WebPageDownloader(httpClient);
        }

        // Haber sayfasını indirip structured-data analizine gönderir.
        public async Task<StructuredDataAnalysisResult> AnalyzeAsync(
            string pageUrl,
            string? newsTitle,
            string? newsDescription,
            string? imageUrl,
            DateTime? publishDate,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pageUrl))
            {
                throw new Exception(
                    "Structured Data analizi için haber URL adresi bulunamadı.");
            }

            var html = await _pageDownloader.DownloadAsync(
                pageUrl, cancellationToken: cancellationToken);

            return AnalyzeHtml(
                pageUrl,
                html,
                newsTitle,
                newsDescription,
                imageUrl,
                publishDate);
        }

        // Tüm JSON-LD bloklarını ayrıştırır ve en uygun makale nesnesini seçer.
        public StructuredDataAnalysisResult AnalyzeHtml(
            string pageUrl,
            string html,
            string? newsTitle,
            string? newsDescription,
            string? imageUrl,
            DateTime? publishDate)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                throw new Exception(
                    "Structured Data analizi için HTML içeriği bulunamadı.");
            }

            var result = new StructuredDataAnalysisResult();

            result.Recommendations.Add(
                "── STRUCTURED DATA ANALİZİ ──");

            var document = new HtmlDocument();
            document.LoadHtml(html);

            var jsonLdNodes = document.DocumentNode
                .SelectNodes(
                    "//script[" +
                    "translate(@type," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')" +
                    "='application/ld+json']");

            if (jsonLdNodes == null ||
                jsonLdNodes.Count == 0)
            {
                AddError(result,
                    "Sayfada JSON-LD structured data bulunamadı.");

                return result;
            }

            result.HasJsonLd = true;
            result.JsonLdBlockCount = jsonLdNodes.Count;
            result.Score += 1;

            AddInformation(result,
                $"Sayfada {jsonLdNodes.Count} adet JSON-LD bloğu bulunmaktadır.");

            var articleObjects = new List<ArticleCandidate>();
            var validJsonBlockCount = 0;
            var invalidJsonBlockCount = 0;

            foreach (var jsonLdNode in jsonLdNodes)
            {
                var jsonText = WebUtility.HtmlDecode(
                    jsonLdNode.InnerText);

                if (string.IsNullOrWhiteSpace(jsonText))
                {
                    AddError(result,
                        "İçeriği boş bir JSON-LD bloğu bulundu.");

                    continue;
                }

                try
                {
                    using var jsonDocument =
                        JsonDocument.Parse(
                            jsonText,
                            new JsonDocumentOptions
                            {
                                AllowTrailingCommas = true,
                                CommentHandling =
                                    JsonCommentHandling.Skip
                            });

                    validJsonBlockCount++;
                    FindArticleObjects(
                        jsonDocument.RootElement,
                        false,
                        articleObjects,
                        result.DetectedTypes);
                }
                catch (JsonException)
                {
                    invalidJsonBlockCount++;

                    AddError(result,
                        "Geçersiz JSON-LD bloğu bulundu; JSON söz dizimini kontrol edin.");
                }
            }

            if (validJsonBlockCount > 0)
            {
                result.HasValidJsonLd = true;
                result.Score += 2;

                AddSuccess(result,
                    $"{validJsonBlockCount} JSON-LD bloğu geçerli JSON yapısındadır.");

                AddInformation(result,
                    "Geçerli JSON sözdizimi tek başına zengin sonuç uygunluğunu garanti etmez; yayın öncesinde Google Rich Results Test ile doğrulanmalıdır.");
            }

            if (invalidJsonBlockCount > 0)
            {
                AddError(result,
                    $"{invalidJsonBlockCount} JSON-LD bloğu geçersizdir.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(result,
                    "Geçersiz JSON-LD bloğu bulunmamaktadır.");
            }

            result.DetectedTypes = result.DetectedTypes
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (result.DetectedTypes.Count > 0)
            {
                AddInformation(result,
                    "Algılanan schema türleri: " +
                    string.Join(
                        ", ",
                        result.DetectedTypes) +
                    ".");
            }

            if (articleObjects.Count == 0)
            {
                AddError(result,
                    "NewsArticle veya Article türünde structured data bulunamadı.");

                return result;
            }

            result.HasArticleSchema = true;
            result.ArticleSchemaCount = articleObjects.Count;
            result.Score += 2;

            AddSuccess(result,
                $"{articleObjects.Count} adet haber makalesi şeması bulundu.");

            if (articleObjects.Count > 1)
            {
                AddWarning(result,
                    "Sayfada birden fazla Article/NewsArticle şeması bulunmaktadır. " +
                    "Aynı haberi temsil eden çakışan şemalar kontrol edilmelidir.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(result,
                    "Sayfada tek bir ana haber makalesi şeması bulunmaktadır.");
            }

            var selectedArticle = SelectBestArticle(
                articleObjects,
                pageUrl,
                newsTitle);

            var article = selectedArticle.Element;

            result.Articles = articleObjects
                .Select(candidate => new StructuredDataArticleResult
                {
                    Type = GetStringValues(candidate.Element.GetProperty("@type"))
                        .Select(GetSchemaTypeName)
                        .FirstOrDefault(type => ArticleTypes.Contains(
                            type, StringComparer.OrdinalIgnoreCase)) ?? string.Empty,
                    Headline = GetStringProperty(candidate.Element, "headline"),
                    MainEntityUrl = candidate.Element.TryGetProperty(
                        "mainEntityOfPage", out var mainEntity)
                        ? ExtractUrls(mainEntity).FirstOrDefault()
                        : null,
                    HasSchemaOrgContext = candidate.HasSchemaOrgContext,
                    IsSelected = candidate == selectedArticle
                })
                .ToList();

            foreach (var candidate in result.Articles)
            {
                AddInformation(result,
                    $"Article adayı: {candidate.Type}; " +
                    $"başlık: {candidate.Headline ?? "yok"}; " +
                    $"ana sayfa: {candidate.MainEntityUrl ?? "yok"}; " +
                    $"durum: {(candidate.IsSelected ? "ana aday seçildi" : "ikincil aday")}.");
            }

            AnalyzeContext(
                article,
                selectedArticle.HasSchemaOrgContext,
                result);

            AnalyzeHeadline(
                article,
                newsTitle,
                result);

            AnalyzeDescription(
                article,
                newsDescription,
                result);

            AnalyzeImage(
                article,
                imageUrl,
                result);

            AnalyzePublishedDate(
                article,
                publishDate,
                result);

            AnalyzeModifiedDate(
                article,
                result);

            AnalyzeAuthor(
                article,
                result);

            AnalyzePublisher(
                article,
                result);

            AnalyzeMainEntityOfPage(
                article,
                pageUrl,
                result);

            AnalyzeOptionalArticleProperties(article, result);

            result.Score = Math.Min(
                result.Score,
                result.MaximumScore);

            return result;
        }

        private static void AnalyzeOptionalArticleProperties(JsonElement article, StructuredDataAnalysisResult result)
        {
            var optionalProperties = new[]
            {
                (Name: "inLanguage", Label: "içerik dili"),
                (Name: "articleSection", Label: "haber kategorisi"),
                (Name: "keywords", Label: "konu/anahtar kelimeler"),
                (Name: "wordCount", Label: "kelime sayısı")
            };
            foreach (var property in optionalProperties)
            {
                if (article.TryGetProperty(property.Name, out var value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
                    AddSuccess(result, $"Structured data {property.Name} ({property.Label}) alanı bulunmaktadır.");
                else
                    AddInformation(result, $"Structured data {property.Name} ({property.Label}) alanı isteğe bağlı olarak eklenebilir.");
            }

            if (article.TryGetProperty("isAccessibleForFree", out var access) &&
                access.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
                AddWarning(result, "isAccessibleForFree alanı boolean (true/false) olmalıdır.");
        }

        private static void FindArticleObjects(
            JsonElement element,
            bool inheritedSchemaOrgContext,
            List<ArticleCandidate> articleObjects,
            List<string> detectedTypes)
        {
            if (element.ValueKind ==
                JsonValueKind.Object)
            {
                var hasSchemaOrgContext = inheritedSchemaOrgContext ||
                                          HasDirectSchemaOrgContext(element);

                if (element.TryGetProperty(
                        "@type",
                        out var typeElement))
                {
                    var types = GetStringValues(
                        typeElement);

                    foreach (var type in types)
                    {
                        var schemaType = GetSchemaTypeName(type);
                        detectedTypes.Add(schemaType);

                        if (ArticleTypes.Contains(
                                schemaType,
                                StringComparer.OrdinalIgnoreCase))
                        {
                            articleObjects.Add(
                                new ArticleCandidate(
                                    element.Clone(),
                                    hasSchemaOrgContext));

                            break;
                        }
                    }
                }

                foreach (var property in
                         element.EnumerateObject())
                {
                    FindArticleObjects(
                        property.Value,
                        hasSchemaOrgContext,
                        articleObjects,
                        detectedTypes);
                }
            }
            else if (element.ValueKind ==
                     JsonValueKind.Array)
            {
                foreach (var child in
                         element.EnumerateArray())
                {
                    FindArticleObjects(
                        child,
                        inheritedSchemaOrgContext,
                        articleObjects,
                        detectedTypes);
                }
            }
        }

        private static void AnalyzeContext(
            JsonElement article,
            bool hasInheritedSchemaOrgContext,
            StructuredDataAnalysisResult result)
        {
            var context = GetStringProperty(
                article,
                "@context");

            if (string.Equals(
                    context,
                    "https://schema.org",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    context,
                    "http://schema.org",
                    StringComparison.OrdinalIgnoreCase) ||
                (string.IsNullOrWhiteSpace(context) &&
                 hasInheritedSchemaOrgContext))
            {
                result.Score += 1;

                AddSuccess(result,
                    "Structured data @context değeri schema.org olarak tanımlanmıştır.");
            }
            else
            {
                AddError(result,
                    "Structured data @context alanı eksik veya schema.org ile uyumlu değildir.");
            }
        }

        private static void AnalyzeHeadline(
            JsonElement article,
            string? newsTitle,
            StructuredDataAnalysisResult result)
        {
            var headline = GetStringProperty(
                article,
                "headline");

            if (string.IsNullOrWhiteSpace(headline))
            {
                AddWarning(result,
                    "Structured data headline alanı bulunamadı; Google için önerilen bir alandır.");

                return;
            }

            result.Score += 1;

            AddSuccess(result,
                "Structured data headline alanı bulunmaktadır.");

            if (!string.IsNullOrWhiteSpace(newsTitle))
            {
                var similarity = CalculateSimilarity(
                    headline,
                    newsTitle);

                if (similarity >= 0.50)
                {
                    AddSuccess(result,
                        "Structured data headline değeri haber başlığıyla uyumludur.");
                }
                else
                {
                    AddWarning(result,
                        "Structured data headline değeri ile haber başlığı arasındaki uyum zayıftır.");
                }
            }
        }

        private static void AnalyzeDescription(
            JsonElement article,
            string? newsDescription,
            StructuredDataAnalysisResult result)
        {
            var description = GetStringProperty(
                article,
                "description");

            if (string.IsNullOrWhiteSpace(description))
            {
                AddWarning(result,
                    "Structured data description alanı bulunamadı; içerik özeti için önerilir.");

                return;
            }

            result.Score += 1;

            AddSuccess(result,
                "Structured data description alanı bulunmaktadır.");

            if (!string.IsNullOrWhiteSpace(
                    newsDescription))
            {
                var similarity = CalculateSimilarity(
                    description,
                    newsDescription);

                if (similarity >= 0.25)
                {
                    AddSuccess(result,
                        "Structured data description değeri haber spotuyla uyumludur.");
                }
                else
                {
                    AddWarning(result,
                        "Structured data description ile haber spotu arasındaki uyum zayıftır.");
                }
            }
        }

        private static void AnalyzeImage(
            JsonElement article,
            string? newsImageUrl,
            StructuredDataAnalysisResult result)
        {
            var imageUrls = GetImageUrls(
                article);

            if (imageUrls.Count == 0)
            {
                AddWarning(result,
                    "Structured data image alanı bulunamadı; zengin sonuç görünümü için önerilir.");

                return;
            }

            var validImageCount = imageUrls.Count(
                IsValidHttpUrl);

            if (validImageCount > 0)
            {
                result.Score += 1;

                AddSuccess(result,
                    $"Structured data içerisinde {validImageCount} geçerli görsel adresi bulunmaktadır.");
            }
            else
            {
                AddError(result,
                    "Structured data image alanındaki adresler geçerli değildir.");
            }

            if (!string.IsNullOrWhiteSpace(newsImageUrl) &&
                imageUrls.Any(x =>
                    AreEquivalentUrls(
                        x,
                        newsImageUrl)))
            {
                AddSuccess(result,
                    "Structured data görseli, kaydedilen haber görseliyle uyumludur.");
            }

            AnalyzeImageDimensions(article, result);
        }

        private static void AnalyzeImageDimensions(
            JsonElement article,
            StructuredDataAnalysisResult result)
        {
            if (!article.TryGetProperty("image", out var imageElement))
            {
                return;
            }

            var imageObjects = imageElement.ValueKind == JsonValueKind.Array
                ? imageElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToList()
                : imageElement.ValueKind == JsonValueKind.Object
                    ? new List<JsonElement> { imageElement }
                    : new List<JsonElement>();

            foreach (var imageObject in imageObjects)
            {
                var width = GetPositiveInteger(imageObject, "width");
                var height = GetPositiveInteger(imageObject, "height");

                if (width.HasValue && height.HasValue)
                {
                    AddInformation(result,
                        $"Structured data görsel ölçüsü {width}x{height} olarak belirtilmiştir.");
                }
                else
                {
                    AddInformation(result,
                        "ImageObject width/height bilgisi eksiktir; görsel boyutu HTML dışından doğrulanmalıdır.");
                }
            }
        }

        private static int? GetPositiveInteger(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var property))
            {
                return null;
            }

            if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out var number))
            {
                return number > 0 ? number : null;
            }

            return int.TryParse(property.ToString(), out number) && number > 0
                ? number
                : null;
        }

        private static void AnalyzePublishedDate(
            JsonElement article,
            DateTime? newsPublishDate,
            StructuredDataAnalysisResult result)
        {
            var datePublished = GetStringProperty(
                article,
                "datePublished");

            if (string.IsNullOrWhiteSpace(datePublished))
            {
                AddWarning(result,
                    "Structured data datePublished alanı bulunamadı; haber tarihi için önerilir.");

                return;
            }

            if (!DateTimeOffset.TryParse(
                    datePublished,
                    out var parsedDate))
            {
                AddError(result,
                    "Structured data datePublished değeri geçerli bir tarih biçiminde değildir.");

                return;
            }

            result.Score += 1;

            AddSuccess(result,
                "Structured data datePublished alanı geçerli bir tarih içermektedir.");

            if (newsPublishDate.HasValue)
            {
                var difference = Math.Abs(
                    (parsedDate.LocalDateTime -
                     newsPublishDate.Value).TotalHours);

                if (difference <= 24)
                {
                    AddSuccess(result,
                        "Structured data yayın tarihi, haber yayın tarihiyle uyumludur.");
                }
                else
                {
                    AddWarning(result,
                        "Structured data yayın tarihi ile RSS yayın tarihi arasında belirgin fark bulunmaktadır.");
                }
            }
        }

        private static void AnalyzeModifiedDate(
            JsonElement article,
            StructuredDataAnalysisResult result)
        {
            var dateModified = GetStringProperty(
                article,
                "dateModified");

            if (string.IsNullOrWhiteSpace(dateModified))
            {
                AddWarning(result,
                    "Structured data dateModified alanı bulunamadı.");

                return;
            }

            if (DateTimeOffset.TryParse(
                    dateModified,
                    out var parsedModifiedDate))
            {
                AddSuccess(result,
                    "Structured data dateModified alanı geçerli bir tarih içermektedir.");

                var publishedDate = GetStringProperty(article, "datePublished");
                if (DateTimeOffset.TryParse(publishedDate, out var parsedPublishedDate) &&
                    parsedModifiedDate < parsedPublishedDate)
                {
                    AddWarning(result,
                        "Structured data dateModified değeri datePublished değerinden daha eskidir.");
                }
            }
            else
            {
                AddError(result,
                    "Structured data dateModified değeri geçerli bir tarih değildir.");
            }
        }

        private static void AnalyzeAuthor(
            JsonElement article,
            StructuredDataAnalysisResult result)
        {
            if (!article.TryGetProperty(
                    "author",
                    out var authorElement))
            {
                AddWarning(result,
                    "Structured data author alanı bulunamadı; yazar bilgisi Google tarafından önerilir.");

                return;
            }

            var authorNames = ExtractNames(
                authorElement);

            if (authorNames.Count == 0)
            {
                AddError(result,
                    "Structured data author alanı bulunmaktadır ancak yazar adı boş veya eksiktir.");

                return;
            }

            result.Score += 1;

            AddSuccess(result,
                "Structured data yazar bilgisi bulunmaktadır: " +
                string.Join(
                    ", ",
                authorNames) +
                ".");

            AnalyzeAuthorTypesAndUrls(authorElement, result);
        }

        private static void AnalyzePublisher(
            JsonElement article,
            StructuredDataAnalysisResult result)
        {
            if (!article.TryGetProperty(
                    "publisher",
                    out var publisherElement))
            {
                AddWarning(result,
                    "Structured data publisher alanı bulunamadı; yayıncı kimliği için önerilir.");

                return;
            }

            var publisherName = GetStringProperty(
                publisherElement,
                "name");

            if (string.IsNullOrWhiteSpace(
                    publisherName))
            {
                AddError(result,
                    "Structured data publisher adı bulunamadı.");
            }
            else
            {
                result.Score += 1;

                AddSuccess(result,
                    $"Structured data yayıncı bilgisi bulunmaktadır: {publisherName}.");
            }

            var publisherType = GetSchemaTypeName(
                GetStringProperty(publisherElement, "@type") ?? string.Empty);

            if (!publisherType.Equals("Organization", StringComparison.OrdinalIgnoreCase) &&
                !publisherType.Equals("Person", StringComparison.OrdinalIgnoreCase))
            {
                AddWarning(result,
                    "Structured data publisher türü Organization veya Person olarak tanımlanmamıştır.");
            }

            if (!publisherElement.TryGetProperty(
                    "logo",
                    out var logoElement))
            {
                AddWarning(result,
                    "Structured data publisher logo alanı bulunamadı.");

                return;
            }

            var logoUrls = ExtractUrls(
                logoElement);

            if (logoUrls.Any(IsValidHttpUrl))
            {
                AddSuccess(result,
                    "Structured data yayıncı logosu geçerli bir URL içermektedir.");
            }
            else
            {
                AddError(result,
                    "Structured data yayıncı logosu eksik veya geçersizdir.");
            }
        }

        private static void AnalyzeMainEntityOfPage(
            JsonElement article,
            string pageUrl,
            StructuredDataAnalysisResult result)
        {
            if (!article.TryGetProperty(
                    "mainEntityOfPage",
                    out var mainEntityElement))
            {
                AddWarning(result,
                    "Structured data mainEntityOfPage alanı bulunamadı.");

                return;
            }

            var urls = ExtractUrls(
                mainEntityElement);

            if (urls.Count == 0)
            {
                AddError(result,
                    "Structured data mainEntityOfPage alanında URL bulunamadı.");

                return;
            }

            if (urls.Any(x =>
                    AreEquivalentUrls(
                        x,
                        pageUrl)))
            {
                AddSuccess(result,
                    "Structured data mainEntityOfPage değeri haber URL adresiyle uyumludur.");
            }
            else
            {
                AddWarning(result,
                    "Structured data mainEntityOfPage değeri haber URL adresinden farklıdır.");
            }
        }

        private static string? GetStringProperty(
            JsonElement element,
            string propertyName)
        {
            if (element.ValueKind !=
                JsonValueKind.Object ||
                !element.TryGetProperty(
                    propertyName,
                    out var property))
            {
                return null;
            }

            if (property.ValueKind ==
                JsonValueKind.String)
            {
                return property.GetString();
            }

            if (property.ValueKind ==
                JsonValueKind.Number ||
                property.ValueKind ==
                JsonValueKind.True ||
                property.ValueKind ==
                JsonValueKind.False)
            {
                return property.ToString();
            }

            return null;
        }

        private static bool HasDirectSchemaOrgContext(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object ||
                !element.TryGetProperty("@context", out var contextElement))
            {
                return false;
            }

            return GetStringValues(contextElement).Any(context =>
                string.Equals(context.TrimEnd('/'), "https://schema.org", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(context.TrimEnd('/'), "http://schema.org", StringComparison.OrdinalIgnoreCase));
        }

        private static string GetSchemaTypeName(string type)
        {
            if (Uri.TryCreate(type, UriKind.Absolute, out var typeUri))
            {
                return typeUri.Segments.LastOrDefault()?.Trim('/') ?? type;
            }

            var separatorIndex = type.LastIndexOfAny(['/', '#']);
            return separatorIndex >= 0 ? type[(separatorIndex + 1)..] : type;
        }

        // Birden fazla şema varsa sayfa URL'si ve başlıkla en çok eşleşeni ana aday seçer.
        private static ArticleCandidate SelectBestArticle(
            IEnumerable<ArticleCandidate> candidates,
            string pageUrl,
            string? newsTitle)
        {
            return candidates
                .OrderByDescending(candidate =>
                {
                    var score = candidate.HasSchemaOrgContext ? 1 : 0;

                    if (candidate.Element.TryGetProperty("mainEntityOfPage", out var mainEntity) &&
                        ExtractUrls(mainEntity).Any(url => AreEquivalentUrls(url, pageUrl)))
                    {
                        score += 4;
                    }

                    var headline = GetStringProperty(candidate.Element, "headline");
                    if (!string.IsNullOrWhiteSpace(headline) &&
                        !string.IsNullOrWhiteSpace(newsTitle))
                    {
                        score += (int)Math.Round(CalculateSimilarity(headline, newsTitle) * 3);
                    }

                    return score;
                })
                .First();
        }

        private static void AddSuccess(
            StructuredDataAnalysisResult result,
            string message) =>
            result.AddRecommendation(SeoAnalysisStatus.Success, message);

        private static void AddInformation(
            StructuredDataAnalysisResult result,
            string message) =>
            result.AddRecommendation(SeoAnalysisStatus.Information, message);

        private static void AddWarning(
            StructuredDataAnalysisResult result,
            string message) =>
            result.AddRecommendation(SeoAnalysisStatus.Warning, message);

        private static void AddError(
            StructuredDataAnalysisResult result,
            string message) =>
            result.AddRecommendation(SeoAnalysisStatus.Error, message);

        private static List<string> GetStringValues(
            JsonElement element)
        {
            var values = new List<string>();

            if (element.ValueKind ==
                JsonValueKind.String)
            {
                var value = element.GetString();

                if (!string.IsNullOrWhiteSpace(value))
                {
                    values.Add(value);
                }
            }
            else if (element.ValueKind ==
                     JsonValueKind.Array)
            {
                foreach (var item in
                         element.EnumerateArray())
                {
                    if (item.ValueKind !=
                        JsonValueKind.String)
                    {
                        continue;
                    }

                    var value = item.GetString();

                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        values.Add(value);
                    }
                }
            }

            return values;
        }

        private static List<string> GetImageUrls(
            JsonElement article)
        {
            if (!article.TryGetProperty(
                    "image",
                    out var imageElement))
            {
                return new List<string>();
            }

            return ExtractUrls(imageElement);
        }

        private static List<string> ExtractUrls(
            JsonElement element)
        {
            var urls = new List<string>();

            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    {
                        var value = element.GetString();

                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            urls.Add(value);
                        }

                        break;
                    }

                case JsonValueKind.Array:
                    {
                        foreach (var child in
                                 element.EnumerateArray())
                        {
                            urls.AddRange(
                                ExtractUrls(child));
                        }

                        break;
                    }

                case JsonValueKind.Object:
                    {
                        var urlPropertyNames = new[]
                        {
                        "url",
                        "@id",
                        "contentUrl"
                    };

                        foreach (var propertyName in
                                 urlPropertyNames)
                        {
                            var value = GetStringProperty(
                                element,
                                propertyName);

                            if (!string.IsNullOrWhiteSpace(value))
                            {
                                urls.Add(value);
                            }
                        }

                        break;
                    }
            }

            return urls
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<string> ExtractNames(
            JsonElement element)
        {
            var names = new List<string>();

            if (element.ValueKind ==
                JsonValueKind.Array)
            {
                foreach (var child in
                         element.EnumerateArray())
                {
                    names.AddRange(
                        ExtractNames(child));
                }
            }
            else if (element.ValueKind ==
                     JsonValueKind.Object)
            {
                var name = GetStringProperty(
                    element,
                    "name");

                if (!string.IsNullOrWhiteSpace(name))
                {
                    names.Add(name);
                }
            }
            else if (element.ValueKind ==
                     JsonValueKind.String)
            {
                var name = element.GetString();

                if (!string.IsNullOrWhiteSpace(name))
                {
                    names.Add(name);
                }
            }

            return names
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void AnalyzeAuthorTypesAndUrls(
            JsonElement authorElement,
            StructuredDataAnalysisResult result)
        {
            var authors = authorElement.ValueKind == JsonValueKind.Array
                ? authorElement.EnumerateArray().ToList()
                : new List<JsonElement> { authorElement };

            if (authors.Any(author => author.ValueKind == JsonValueKind.String))
            {
                AddWarning(result,
                    "Structured data author değeri yalnızca metin olarak verilmiş; Person veya Organization nesnesi önerilir.");
            }

            foreach (var author in authors.Where(author => author.ValueKind == JsonValueKind.Object))
            {
                var authorType = GetSchemaTypeName(
                    GetStringProperty(author, "@type") ?? string.Empty);

                if (!authorType.Equals("Person", StringComparison.OrdinalIgnoreCase) &&
                    !authorType.Equals("Organization", StringComparison.OrdinalIgnoreCase))
                {
                    AddWarning(result,
                        "Structured data author türü Person veya Organization olarak tanımlanmamıştır.");
                }

                var authorUrl = GetStringProperty(author, "url");
                if (string.IsNullOrWhiteSpace(authorUrl))
                {
                    AddInformation(result,
                        "Structured data yazar profil URL'si bulunmamaktadır; benzersiz yazar tanımlaması için önerilir.");
                }
                else if (!IsValidHttpUrl(authorUrl))
                {
                    AddWarning(result,
                        "Structured data yazar profil URL'si geçerli bir HTTP/HTTPS adresi değildir.");
                }
            }
        }

        private static double CalculateSimilarity(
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

            var firstNormalized = NewsUrlNormalizer.Normalize(firstUri.AbsoluteUri);
            var secondNormalized = NewsUrlNormalizer.Normalize(secondUri.AbsoluteUri);

            return string.Equals(
                firstNormalized,
                secondNormalized,
                   StringComparison.OrdinalIgnoreCase);
        }

        private sealed record ArticleCandidate(
            JsonElement Element,
            bool HasSchemaOrgContext);
    }
}
