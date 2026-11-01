namespace NewsSeoAnalyzer.Models
{
    // Hata ekranında log takibi için gösterilen istek kimliğini taşır.
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        public int StatusCode { get; set; } = 500;
        public string Title { get; set; } = "Bir hata oluştu";
        public string Message { get; set; } = "İşleminiz tamamlanamadı. Lütfen tekrar deneyiniz.";
        public string Icon { get; set; } = "bi-exclamation-triangle";

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
