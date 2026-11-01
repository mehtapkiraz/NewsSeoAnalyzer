namespace NewsSeoAnalyzer.Models
{
    // HTML, CSS, JavaScript ve mobil uyumluluk kontrollerinin sonucunu taşır.
    public sealed class TechnicalAnalysisResult
    {
        public int Score { get; set; }
        public int MaximumScore { get; set; } = 15;
        public List<string> Recommendations { get; } = new();
    }
}
