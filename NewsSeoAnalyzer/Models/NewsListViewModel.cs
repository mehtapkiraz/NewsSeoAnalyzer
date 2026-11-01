namespace NewsSeoAnalyzer.Models
{
    // Haber listesiyle birlikte filtre ve sayfalama durumunu View'a taşır.
    public class NewsListViewModel
    {
        public List<News> NewsList { get; set; } = new();

        public List<RssSource> RssSources { get; set; } = new();

        public string? SearchText { get; set; }

        public string? SeoStatus { get; set; }

        public int? RssSourceId { get; set; }

        public int CurrentPage { get; set; }

        public int TotalPages { get; set; }

        public int TotalNewsCount { get; set; }

        public bool HasPreviousPage
        {
            get
            {
                return CurrentPage > 1;
            }
        }

        public bool HasNextPage
        {
            get
            {
                return CurrentPage < TotalPages;
            }
        }
    }
}
