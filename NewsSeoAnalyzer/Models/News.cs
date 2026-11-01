using System.ComponentModel.DataAnnotations;

namespace NewsSeoAnalyzer.Models
{
    // Tek bir haberin temel bilgilerini, SEO sonuçlarını ve AI önerilerini temsil eder.
    public class News
    {
        public int Id { get; set; }

        [Required]
        [StringLength(300)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        public string? Content { get; set; }

        [Required]
        [Url]
        public string Url { get; set; } = string.Empty;

        [StringLength(2048)]
        public string? NormalizedUrl { get; set; }

        [Url]
        public string? ImageUrl { get; set; }

        public DateTime? PublishDate { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.Now;

        // Klasik SEO analizinin toplam ve kategori bazlı puanlarıdır.
        public int? SeoScore { get; set; }
        public int? ContentSeoScore { get; set; }
        public int? MetaSeoScore { get; set; }
        public int? StructuredDataSeoScore { get; set; }
        public int? TechnicalSeoScore { get; set; }
        // PageSpeed/Lighthouse puanları ve Core Web Vitals değerleridir.
        public int? PageSpeedPerformanceScore { get; set; }
        public int? PageSpeedAccessibilityScore { get; set; }
        public int? PageSpeedBestPracticesScore { get; set; }
        public int? PageSpeedSeoScore { get; set; }
        public double? LargestContentfulPaintMs { get; set; }
        public double? CumulativeLayoutShift { get; set; }
        public double? TotalBlockingTimeMs { get; set; }
        public string? SeoRecommendations { get; set; }

        public DateTime? SeoAnalyzedDate { get; set; }
        // Yapay zekâ tarafından önerilen haber başlığı
        [StringLength(300)]
        public string? AiSuggestedTitle { get; set; }

        // Yapay zekâ tarafından oluşturulan meta açıklaması
        [StringLength(1000)]
        public string? AiMetaDescription { get; set; }

        // Yapay zekâ tarafından önerilen anahtar kelimeler
        public string? AiKeywords { get; set; }

        // Yapay zekânın haber hakkındaki genel değerlendirmesi
        public string? AiEvaluation { get; set; }

        // Yapay zekânın içerik geliştirme önerileri
        public string? AiRecommendations { get; set; }

        // Yapay zekâ analizinin yapıldığı tarih
        public DateTime? AiAnalyzedDate { get; set; }

        // Yabancı anahtar ve navigation property haberin hangi kaynağa ait olduğunu gösterir.
        public int RssSourceId { get; set; }

        public RssSource? RssSource { get; set; }

    }
}
