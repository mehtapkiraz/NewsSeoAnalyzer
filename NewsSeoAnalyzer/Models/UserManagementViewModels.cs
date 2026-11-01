using System.ComponentModel.DataAnnotations;

namespace NewsSeoAnalyzer.Models
{
    // Yönetim ekranında tek bir kullanıcının kimlik ve rol bilgisini gösterir.
    public sealed class UserListItemViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    // Admin'in oluşturacağı yeni kullanıcıdan alınan ve doğrulanan alanları taşır.
    public sealed class CreateUserViewModel
    {
        [Required(ErrorMessage = "Ad zorunludur.")]
        [StringLength(ApplicationUser.MaximumNameLength,
            ErrorMessage = "Ad en fazla {1} karakter olmalıdır.")]
        [Display(Name = "Ad")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Soyad zorunludur.")]
        [StringLength(ApplicationUser.MaximumNameLength,
            ErrorMessage = "Soyad en fazla {1} karakter olmalıdır.")]
        [Display(Name = "Soyad")]
        public string LastName { get; set; } = string.Empty;

        [Required(ErrorMessage = "E-posta adresi zorunludur.")]
        [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
        [Display(Name = "E-posta")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Şifre zorunludur.")]
        [StringLength(Services.MaximumPasswordLengthValidator.MaximumLength, MinimumLength = 6,
            ErrorMessage = "Şifre en az {2}, en fazla {1} karakter olmalıdır.")]
        [DataType(DataType.Password)]
        [Display(Name = "Şifre")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Şifre tekrarı zorunludur.")]
        [StringLength(Services.MaximumPasswordLengthValidator.MaximumLength,
            ErrorMessage = "Şifre tekrarı en fazla {1} karakter olmalıdır.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "Şifreler birbiriyle eşleşmiyor.")]
        [Display(Name = "Şifre Tekrar")]
        public string ConfirmPassword { get; set; } = string.Empty;

    }

    // Mevcut kullanıcının yalnızca ekranda gösterilecek ad ve soyadını günceller.
    public sealed class EditUserNameViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ad zorunludur.")]
        [StringLength(ApplicationUser.MaximumNameLength,
            ErrorMessage = "Ad en fazla {1} karakter olmalıdır.")]
        [Display(Name = "Ad")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Soyad zorunludur.")]
        [StringLength(ApplicationUser.MaximumNameLength,
            ErrorMessage = "Soyad en fazla {1} karakter olmalıdır.")]
        [Display(Name = "Soyad")]
        public string LastName { get; set; } = string.Empty;
    }

    // Silme onay ekranında kullanıcıya gösterilecek temel hesap bilgilerini taşır.
    public sealed class DeleteUserViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }
}
