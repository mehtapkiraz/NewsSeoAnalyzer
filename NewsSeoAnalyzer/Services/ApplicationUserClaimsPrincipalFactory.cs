using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Ad-soyadı giriş çerezine ekler; her sayfada tekrar veritabanı sorgusu yapılmaz.
    public sealed class ApplicationUserClaimsPrincipalFactory
        : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
    {
        public const string DisplayNameClaimType = "display_name";

        public ApplicationUserClaimsPrincipalFactory(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IOptions<IdentityOptions> options)
            : base(userManager, roleManager, options)
        {
        }

        protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
        {
            var identity = await base.GenerateClaimsAsync(user);
            if (!string.IsNullOrWhiteSpace(user.DisplayName))
                identity.AddClaim(new Claim(DisplayNameClaimType, user.DisplayName));

            return identity;
        }
    }
}
