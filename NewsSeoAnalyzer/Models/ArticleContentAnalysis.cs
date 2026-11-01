namespace NewsSeoAnalyzer.Models
{
    // Kullanıcıya görünen başlık, spot ve ana içerikten çıkarılan ölçümleri taşır.
    public class ArticleContentAnalysis
    {
        public string Text { get; set; } = string.Empty;

        public string VisibleTitle { get; set; } = string.Empty;

        public string VisibleDescription { get; set; } = string.Empty;

        public int ParagraphCount { get; set; }

        public int HeadingCount { get; set; }

        public int LinkCount { get; set; }

        public int ImageCount { get; set; }

        public int ImagesWithAltCount { get; set; }
    }
}
