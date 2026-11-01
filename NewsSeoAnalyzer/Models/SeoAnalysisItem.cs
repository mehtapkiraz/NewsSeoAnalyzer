namespace NewsSeoAnalyzer.Models
{
    // Kullanıcıya gösterilecek tek analiz mesajını ve durumunu taşır.
    public class SeoAnalysisItem
    {
        public string Message { get; set; } = string.Empty;

        public SeoAnalysisStatus Status { get; set; }

        public string ToStorageString()
        {
            var statusText = Status switch
            {
                SeoAnalysisStatus.Success => "SUCCESS",
                SeoAnalysisStatus.Information => "INFO",
                SeoAnalysisStatus.Warning => "WARNING",
                SeoAnalysisStatus.Error => "ERROR",
                _ => "INFO"
            };

            return $"[{statusText}] {Message}";
        }

        public static SeoAnalysisItem FromStorageString(
            string? storedValue)
        {
            if (string.IsNullOrWhiteSpace(storedValue))
            {
                return new SeoAnalysisItem
                {
                    Status = SeoAnalysisStatus.Information,
                    Message = string.Empty
                };
            }

            var value = storedValue.Trim();

            if (value.StartsWith(
                    "[SUCCESS]",
                    StringComparison.OrdinalIgnoreCase))
            {
                return CreateItem(
                    value,
                    "[SUCCESS]",
                    SeoAnalysisStatus.Success);
            }

            if (value.StartsWith(
                    "[INFO]",
                    StringComparison.OrdinalIgnoreCase))
            {
                return CreateItem(
                    value,
                    "[INFO]",
                    SeoAnalysisStatus.Information);
            }

            if (value.StartsWith(
                    "[WARNING]",
                    StringComparison.OrdinalIgnoreCase))
            {
                return CreateItem(
                    value,
                    "[WARNING]",
                    SeoAnalysisStatus.Warning);
            }

            if (value.StartsWith(
                    "[ERROR]",
                    StringComparison.OrdinalIgnoreCase))
            {
                return CreateItem(
                    value,
                    "[ERROR]",
                    SeoAnalysisStatus.Error);
            }

            /*
             * Eski analiz kayıtlarında durum bilgisi bulunmuyor.
             * Bu nedenle eski kayıtlar tarafsız bilgi olarak gösterilir.
             * Analiz yenilendiğinde yeni durum sistemi kullanılır.
             */
            return new SeoAnalysisItem
            {
                Status = SeoAnalysisStatus.Information,
                Message = value
            };
        }

        private static SeoAnalysisItem CreateItem(
            string value,
            string prefix,
            SeoAnalysisStatus status)
        {
            return new SeoAnalysisItem
            {
                Status = status,
                Message = value[prefix.Length..].Trim()
            };
        }
    }
}
