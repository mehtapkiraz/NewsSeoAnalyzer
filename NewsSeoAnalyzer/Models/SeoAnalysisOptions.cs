namespace NewsSeoAnalyzer.Models
{
    // appsettings.json içindeki SeoAnalysis bölümünün tip güvenli C# karşılığıdır.
    public class SeoAnalysisOptions
    {
        public int MinimumTitleLength { get; set; } = 30;
        public int MaximumTitleLength { get; set; } = 70;
        public int MinimumDescriptionLength { get; set; } = 120;
        public int MaximumDescriptionLength { get; set; } = 300;
        public int RecommendedContentWordCount { get; set; } = 300;
        public int StrongContentWordCount { get; set; } = 500;
        public int ContentMaximumScore { get; set; } = 50;
        public int MetaMaximumScore { get; set; } = 20;
        public int StructuredDataMaximumScore { get; set; } = 15;
        public int TechnicalMaximumScore { get; set; } = 15;
        public bool EnablePageSpeedInsights { get; set; } = true;
        public string? PageSpeedApiKey { get; set; }
        public string PageSpeedStrategy { get; set; } = "mobile";
    }
}
