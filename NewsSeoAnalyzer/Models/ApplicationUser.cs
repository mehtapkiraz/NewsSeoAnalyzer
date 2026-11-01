using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace NewsSeoAnalyzer.Models
{
    // Identity hesabına e-posta dışında ekranda gösterilecek ad ve soyad bilgilerini ekler.
    public sealed class ApplicationUser : IdentityUser
    {
        public const int MaximumNameLength = 20;

        [Required]
        [StringLength(MaximumNameLength)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [StringLength(MaximumNameLength)]
        public string LastName { get; set; } = string.Empty;

        public string DisplayName =>
            string.Join(' ', new[] { FirstName, LastName }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }
}
