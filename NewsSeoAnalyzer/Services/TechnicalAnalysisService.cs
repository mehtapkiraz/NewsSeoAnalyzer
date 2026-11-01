using HtmlAgilityPack;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // HTML yapısı, başlık düzeni, görseller, CSS/JS ve mobil/erişilebilirlik sinyallerini inceler.
    public sealed class TechnicalAnalysisService
    {
        // İndirilmiş HTML üzerinde teknik kontrolleri çalıştırıp puan ve önerileri döndürür.
        public TechnicalAnalysisResult AnalyzeHtml(string pageUrl, string html)
        {
            var result = new TechnicalAnalysisResult();
            result.Recommendations.Add("── TEKNİK SEO / HTML-CSS-JAVASCRIPT ANALİZİ ──");
            var document = new HtmlDocument();
            document.LoadHtml(html);

            Check(result, document.DocumentNode.SelectSingleNode("//html")?.GetAttributeValue("lang", "") is { Length: > 0 }, 1,
                "HTML dil bildirimi (lang) mevcut.", "HTML etiketinde lang bildirimi eksik; erişilebilirlik ve dil hedefleme sinyali zayıflar.");

            var h1Nodes = document.DocumentNode.SelectNodes("//h1")?.ToList() ?? new();
            Check(result, h1Nodes.Count == 1, 2,
                "Sayfada tek bir ana H1 bulunuyor.", $"Sayfada {h1Nodes.Count} H1 bulundu; haberin görünür ana başlığı için bir adet belirgin H1 kullanın.");

            var headings = document.DocumentNode.SelectNodes("//h1|//h2|//h3|//h4|//h5|//h6")?.ToList() ?? new();
            var levels = headings.Select(x => int.Parse(x.Name[1..])).ToList();
            var skippedLevel = levels.Zip(levels.Skip(1), (first, second) => second > first + 1).Any(x => x);
            Check(result, !skippedLevel, 1, "Başlık hiyerarşisinde seviye atlama yok.", "Başlık hiyerarşisinde seviye atlanıyor (ör. H2’den H4’e); yapıyı sıralı kurun.");

            var images = document.DocumentNode.SelectNodes("//img")?.ToList() ?? new();
            var missingAlt = images.Count(x => string.IsNullOrWhiteSpace(x.GetAttributeValue("alt", "")));
            Check(result, images.Count == 0 || missingAlt == 0, 1,
                "Tüm görsellerde açıklayıcı alt metin mevcut.", $"{missingAlt} görselde alt metin eksik veya boş.");
            var unsizedImages = images.Count(x => !x.Attributes.Contains("width") || !x.Attributes.Contains("height"));
            Check(result, images.Count == 0 || unsizedImages == 0, 1,
                "Görsel boyutları HTML üzerinde tanımlı; layout shift riski azaltılmış.", $"{unsizedImages} görselde width/height eksik; CLS riski oluşabilir.");
            var lazyHero = images.FirstOrDefault()?.GetAttributeValue("loading", "").Equals("lazy", StringComparison.OrdinalIgnoreCase) == true;
            Check(result, !lazyHero, 1, "İlk/hero görsel lazy-load ile geciktirilmiyor.", "İlk/hero görsel loading=lazy kullanıyor; bu LCP’yi geciktirebilir.");

            var scripts = document.DocumentNode.SelectNodes("//script[@src]")?.ToList() ?? new();
            var blockingScripts = scripts.Count(x => !x.Attributes.Contains("defer") && !x.Attributes.Contains("async") && x.Ancestors("head").Any());
            Check(result, blockingScripts == 0, 2, "Head içindeki dış JavaScript dosyaları render-blocking değil.", $"Head içinde {blockingScripts} olası render-blocking JavaScript dosyası var; defer/async veya uygun taşıma değerlendirin.");

            var styleSheets = document.DocumentNode.SelectNodes("//link[contains(translate(@rel,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz'),'stylesheet')]")?.Count ?? 0;
            var inlineStyleBytes = document.DocumentNode.SelectNodes("//style")?.Sum(x => x.InnerText.Length) ?? 0;
            Check(result, styleSheets <= 6, 1, $"CSS dosyası sayısı makul ({styleSheets}).", $"{styleSheets} ayrı CSS dosyası render gecikmesi oluşturabilir; kritik CSS ve birleştirme/minification değerlendirin.");
            Check(result, inlineStyleBytes <= 50_000, 1, "Inline CSS boyutu makul.", $"Inline CSS yaklaşık {inlineStyleBytes / 1024d:0.#} KB; kullanılmayan/kritik olmayan stilleri ayırın.");

            var domNodes = document.DocumentNode.Descendants().Count(x => x.NodeType == HtmlNodeType.Element);
            Check(result, domNodes <= 1500, 1, $"DOM boyutu makul ({domNodes} element).", $"DOM {domNodes} element içeriyor; büyük DOM stil/layout maliyetini artırabilir.");

            var formsWithoutLabels = document.DocumentNode.SelectNodes("//input[not(@type='hidden')]|//select|//textarea")?
                .Count(x => string.IsNullOrWhiteSpace(x.GetAttributeValue("aria-label", "")) &&
                    string.IsNullOrWhiteSpace(x.GetAttributeValue("aria-labelledby", "")) &&
                    (string.IsNullOrWhiteSpace(x.Id) || document.GetElementbyId(x.Id) == null ||
                     document.DocumentNode.SelectSingleNode($"//label[@for='{x.Id}']") == null)) ?? 0;
            Check(result, formsWithoutLabels == 0, 1, "Form kontrolleri erişilebilir biçimde etiketlenmiş.", $"{formsWithoutLabels} form kontrolünde label/aria-label eksik.");

            var insecureResources = document.DocumentNode.SelectNodes("//*[@src or @href]")?.Count(x =>
                x.GetAttributeValue("src", x.GetAttributeValue("href", "")).StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? 0;
            Check(result, !pageUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || insecureResources == 0, 1,
                "HTTPS sayfada açık HTTP kaynağı bulunmadı.", $"HTTPS sayfada {insecureResources} güvensiz HTTP kaynak çağrısı var (mixed content).");

            var noscript = document.DocumentNode.SelectSingleNode("//noscript") != null;
            var bodyText = HtmlEntity.DeEntitize(document.DocumentNode.SelectSingleNode("//body")?.InnerText ?? "").Trim();
            Check(result, bodyText.Length >= 200 || noscript, 1, "Ana içerik ilk HTML yanıtında erişilebilir.", "İlk HTML yanıtında yeterli görünür metin yok; içerik yalnızca JavaScript ile üretiliyorsa tarama/render riskini test edin.");
            return result;
        }

        private static void Check(TechnicalAnalysisResult result, bool passed, int points, string success, string failure)
        {
            if (passed) result.Score += points;
            result.Recommendations.Add(new SeoAnalysisItem
            {
                Status = passed ? SeoAnalysisStatus.Success : SeoAnalysisStatus.Warning,
                Message = passed ? success : failure
            }.ToStorageString());
        }
    }
}
