namespace NewsSeoAnalyzer.Models
{
    // Meta etiketlerinden bulunan değerleri, puanı ve önerileri bir araya getirir.
    public class MetaAnalysisResult
    {
        public int Score { get; set; }

        public int MaximumScore { get; set; } = 25;

        public List<string> Recommendations { get; set; } = new();

        public string? PageTitle { get; set; }

        public string? MetaDescription { get; set; }

        public string? CanonicalUrl { get; set; }

        public string? RobotsContent { get; set; }

        public string? Charset { get; set; }

        public string? ViewportContent { get; set; }

        public string? FinalUrl { get; set; }

        public int? HttpStatusCode { get; set; }

        public List<string> XRobotsTags { get; set; } = new();

        public Dictionary<string, string?> OpenGraphTags { get; set; }
            = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string?> TwitterTags { get; set; }
            = new(StringComparer.OrdinalIgnoreCase);
    }
}
