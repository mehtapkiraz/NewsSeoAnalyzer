namespace NewsSeoAnalyzer.Models
{
    // Ana sayfadaki sayaçları ve son haberleri tek nesne halinde View'a taşır.
    public class DashboardViewModel
    {
        public int TotalRssSources { get; set; }

        public int TotalNews { get; set; }

        public int AnalyzedNews { get; set; }

        public double AverageSeoScore { get; set; }

        public List<News> LatestNews { get; set; } = new();
    }
}
