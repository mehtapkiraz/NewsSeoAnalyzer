using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    // Giriş formunu gösterir, kimlik bilgilerini doğrular ve güvenli dönüş adresini yönetir.
    public class LoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _configuration;

        public LoginModel(
            SignInManager<ApplicationUser> signInManager,
            IConfiguration configuration)
        {
            _signInManager = signInManager;
            _configuration = configuration;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string ReturnUrl { get; set; } = "/";
        public bool RegistrationAvailable { get; set; }

        [TempData]
        public string? ErrorMessage { get; set; }

        // Kullanıcıdan alınan e-posta, parola ve beni hatırla alanlarının doğrulama modelidir.
        public class InputModel
        {
            [Required(ErrorMessage = "E-posta adresi zorunludur.")]
            [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
            [Display(Name = "E-posta")]
            public string Email { get; set; } = string.Empty;

            [Required(ErrorMessage = "Şifre zorunludur.")]
            [DataType(DataType.Password)]
            [Display(Name = "Şifre")]
            public string Password { get; set; } = string.Empty;

            [Display(Name = "Beni hatırla")]
            public bool RememberMe { get; set; }
        }

        // GET isteğinde dış kimlik çerezlerini temizler ve kayıt seçeneğinin durumunu belirler.
        public void OnGet(string? returnUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(ErrorMessage))
            {
                ModelState.AddModelError(
                    string.Empty,
                    ErrorMessage);
            }

            ReturnUrl = returnUrl ?? Url.Content("~/");
            RegistrationAvailable =
                _configuration.GetValue(
                    "Security:AllowRegistration",
                    _configuration.GetValue("Security:AllowInitialRegistration", true));
        }

        // POST isteğinde parolayı kontrol eder; yalnızca güvenli yerel adrese yönlendirir.
        public async Task<IActionResult> OnPostAsync(
            string? returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");

            if (!ModelState.IsValid)
            {
                ReturnUrl = returnUrl;
                return Page();
            }

            var result = await _signInManager.PasswordSignInAsync(
                Input.Email.Trim(),
                Input.Password,
                Input.RememberMe,
                lockoutOnFailure: true);

            if (result.Succeeded)
            {
                return Url.IsLocalUrl(returnUrl)
                    ? LocalRedirect(returnUrl)
                    : LocalRedirect(Url.Content("~/"));
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Çok fazla başarısız giriş yapıldı. Hesap geçici olarak kilitlendi.");

                ReturnUrl = returnUrl;
                return Page();
            }

            ModelState.AddModelError(
                string.Empty,
                "E-posta adresi veya şifre hatalı.");

            ReturnUrl = returnUrl;
            return Page();
        }
    }
}
