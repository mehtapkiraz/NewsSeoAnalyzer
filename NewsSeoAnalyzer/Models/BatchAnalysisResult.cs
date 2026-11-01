namespace NewsSeoAnalyzer.Models
{
    // Toplu analiz sonunda toplam, başarılı ve başarısız kayıt sayılarını taşır.
    public sealed record BatchAnalysisResult(int Total, int Succeeded, int Failed);
}
