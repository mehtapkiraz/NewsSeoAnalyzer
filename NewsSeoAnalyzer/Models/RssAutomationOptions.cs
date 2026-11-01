namespace NewsSeoAnalyzer.Models
{
    // Otomatik RSS taramasının açık/kapalı durumunu ve çalışma aralıklarını tutar.
    public sealed class RssAutomationOptions
    {
        public bool Enabled { get; set; } = true;
        public int IntervalMinutes { get; set; } = 30;
        public int InitialDelaySeconds { get; set; } = 10;
    }
}
