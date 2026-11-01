using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    // Açık kayıt ayarında yeni hesap oluşturur ve bütün kullanıcılara Admin rolü verir.
    public class RegisterModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IConfiguration _configuration;

        public RegisterModel(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _configuration = configuration;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string ReturnUrl { get; set; } = "/";

        // Kayıt formundaki e-posta, parola ve parola tekrarının doğrulama modelidir.
        public class InputModel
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
            [StringLength(
                MaximumPasswordLengthValidator.MaximumLength,
                ErrorMessage = "Şifre en az {2}, en fazla {1} karakter olmalıdır.",
                MinimumLength = 6)]
            [DataType(DataType.Password)]
            [Display(Name = "Şifre")]
            public string Password { get; set; } = string.Empty;

            [Required(ErrorMessage = "Şifre tekrarı zorunludur.")]
            [StringLength(
                MaximumPasswordLengthValidator.MaximumLength,
                ErrorMessage = "Şifre tekrarı en fazla {1} karakter olmalıdır.")]
            [DataType(DataType.Password)]
            [Compare(
                nameof(Password),
                ErrorMessage = "Şifreler birbiriyle eşleşmiyor.")]
            [Display(Name = "Şifre Tekrar")]
            public string ConfirmPassword { get; set; } = string.Empty;
        }

        // Kayıt özelliği kapalıysa sayfayı gizler; açıksa kullanıcı sayısından bağımsız gösterir.
        public IActionResult OnGet(string? returnUrl = null)
        {
            if (!RegistrationIsAllowed())
                return NotFound();

            ReturnUrl = returnUrl ?? Url.Content("~/");
            return Page();
        }

        // E-postayı standartlaştırır, kullanıcıyı oluşturur ve Admin rolünü atar.
        public async Task<IActionResult> OnPostAsync(
            string? returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");

            if (!RegistrationIsAllowed())
                return NotFound();

            if (!ModelState.IsValid)
            {
                ReturnUrl = returnUrl;
                return Page();
            }

            var normalizedEmail = Input.Email.Trim();
            var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
            if (existingUser != null)
            {
                ModelState.AddModelError(
                    "Input.Email",
                    "Bu e-posta adresi zaten kayıtlıdır.");
                ReturnUrl = returnUrl;
                return Page();
            }

            const string targetRole = IdentityBootstrapService.AdminRole;

            var user = new ApplicationUser
            {
                UserName = normalizedEmail,
                Email = normalizedEmail,
                FirstName = Input.FirstName.Trim(),
                LastName = Input.LastName.Trim()
            };

            var result = await _userManager.CreateAsync(
                user,
                Input.Password);

            if (result.Succeeded)
            {
                if (!await _roleManager.RoleExistsAsync(targetRole))
                {
                    var createRoleResult = await _roleManager.CreateAsync(new IdentityRole(targetRole));
                    if (!createRoleResult.Succeeded)
                    {
                        await _userManager.DeleteAsync(user);
                        throw new InvalidOperationException("Kullanıcı rolü oluşturulamadı.");
                    }
                }

                var roleResult = await _userManager.AddToRoleAsync(user, targetRole);
                if (!roleResult.Succeeded)
                {
                    // Rolü olmayan kullanılamaz bir hesap bırakmamak için başarısız kayıt geri alınır.
                    await _userManager.DeleteAsync(user);
                    ModelState.AddModelError(string.Empty, "Kullanıcı rolü atanamadı. Lütfen tekrar deneyiniz.");
                    ReturnUrl = returnUrl;
                    return Page();
                }

                await _signInManager.SignInAsync(
                    user,
                    isPersistent: false);

                return Url.IsLocalUrl(returnUrl)
                    ? LocalRedirect(returnUrl)
                    : LocalRedirect(Url.Content("~/"));
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(
                    string.Empty,
                    TranslateIdentityError(error.Code));
            }

            ReturnUrl = returnUrl;
            return Page();
        }

        private bool RegistrationIsAllowed() =>
            _configuration.GetValue(
                "Security:AllowRegistration",
                _configuration.GetValue("Security:AllowInitialRegistration", true));

        private static string TranslateIdentityError(string errorCode)
        {
            return errorCode switch
            {
                "DuplicateEmail" =>
                    "Bu e-posta adresi zaten kayıtlıdır.",

                "DuplicateUserName" =>
                    "Bu e-posta adresi zaten kayıtlıdır.",

                "PasswordTooShort" =>
                    "Şifre en az 6 karakter olmalıdır.",

                "PasswordTooLong" =>
                    $"Şifre en fazla {MaximumPasswordLengthValidator.MaximumLength} karakter olmalıdır.",

                "PasswordRequiresDigit" =>
                    "Şifre en az bir rakam içermelidir.",

                "PasswordRequiresLower" =>
                    "Şifre en az bir küçük harf içermelidir.",

                "PasswordRequiresUpper" =>
                    "Şifre en az bir büyük harf içermelidir.",

                _ =>
                    "Kayıt işlemi tamamlanamadı. Bilgileri kontrol ediniz."
            };
        }
    }
}
