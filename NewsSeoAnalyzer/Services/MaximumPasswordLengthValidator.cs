using Microsoft.AspNetCore.Identity;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Model doğrulaması atlanmış olsa bile 15 karakterden uzun yeni şifreleri Identity seviyesinde reddeder.
    public sealed class MaximumPasswordLengthValidator : IPasswordValidator<ApplicationUser>
    {
        public const int MaximumLength = 15;

        public Task<IdentityResult> ValidateAsync(
            UserManager<ApplicationUser> manager,
            ApplicationUser user,
            string? password)
        {
            if (password?.Length > MaximumLength)
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError
                {
                    Code = "PasswordTooLong",
                    Description = $"Şifre en fazla {MaximumLength} karakter olmalıdır."
                }));
            }

            return Task.FromResult(IdentityResult.Success);
        }
    }
}
