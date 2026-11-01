namespace NewsSeoAnalyzer.Models
{
    // PageSpeed API'den gelen Lighthouse puanlarını ve performans metriklerini taşır.
    public sealed class PageSpeedAnalysisResult
    {
        public bool IsAvailable { get; set; }
        public int? PerformanceScore { get; set; }
        public int? AccessibilityScore { get; set; }
        public int? BestPracticesScore { get; set; }
        public int? SeoScore { get; set; }
        public double? LargestContentfulPaintMs { get; set; }
        public double? CumulativeLayoutShift { get; set; }
        public double? TotalBlockingTimeMs { get; set; }
        public List<string> Recommendations { get; } = new();
    }
}
