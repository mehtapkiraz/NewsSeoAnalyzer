namespace NewsSeoAnalyzer.Models
{
    // JSON-LD blokları ve haber şemaları için genel analiz sonucunu taşır.
    public class StructuredDataAnalysisResult
    {
        public int Score { get; set; }

        public int MaximumScore { get; set; } = 15;

        public bool HasJsonLd { get; set; }

        public bool HasValidJsonLd { get; set; }

        public bool HasArticleSchema { get; set; }

        public int JsonLdBlockCount { get; set; }

        public int ArticleSchemaCount { get; set; }

        public List<string> DetectedTypes { get; set; } = new();

        public List<StructuredDataArticleResult> Articles { get; set; } = new();

        public List<string> Recommendations { get; set; } = new();

        public void AddRecommendation(
            SeoAnalysisStatus status,
            string message)
        {
            Recommendations.Add(
                new SeoAnalysisItem
                {
                    Status = status,
                    Message = message
                }.ToStorageString());
        }
    }

    // Bulunan her Article/NewsArticle nesnesinin temel alanlarını temsil eder.
    public class StructuredDataArticleResult
    {
        public string Type { get; set; } = string.Empty;
        public string? Headline { get; set; }
        public string? MainEntityUrl { get; set; }
        public bool HasSchemaOrgContext { get; set; }
        public bool IsSelected { get; set; }
    }
}
