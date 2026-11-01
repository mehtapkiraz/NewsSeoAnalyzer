using System.ComponentModel.DataAnnotations;
namespace NewsSeoAnalyzer.Models
{
    // Haberlerin çekildiği bir RSS kaynağını ve bu kaynağa bağlı haberleri temsil eder.
    public class RssSource
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Kaynak adı zorunludur.")]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "RSS adresi zorunludur.")]
        [Url(ErrorMessage = "Geçerli bir URL giriniz.")]
        public string Url { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;

        public DateTime CreatedDate { get; set; } = DateTime.Now;

        // Son tarama zamanı boş olabilir; News koleksiyonu bire-çok ilişkiyi kurar.
        public DateTime? LastReadDate { get; set; }
        public List<News> News { get; set; } = new List<News>();
    }
}
