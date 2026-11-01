using Microsoft.AspNetCore.Identity;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Uygulama açılırken Admin rolünü hazırlar ve bütün kullanıcıların Admin olmasını sağlar.
    public sealed class IdentityBootstrapService : IHostedService
    {
        public const string AdminRole = "Admin";
        private const string LegacyEditorRole = "Editor";
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<IdentityBootstrapService> _logger;

        public IdentityBootstrapService(
            IServiceScopeFactory scopeFactory,
            ILogger<IdentityBootstrapService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        // Eksik rolleri oluşturur ve var olan rolsüz kullanıcıların erişimini korur.
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            if (!await roleManager.RoleExistsAsync(AdminRole))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(AdminRole));
                if (!result.Succeeded)
                    throw new InvalidOperationException("Admin rolü oluşturulamadı.");
            }

            // Önceden Editor olanlar dahil bütün mevcut hesaplar Admin'e yükseltilir.
            foreach (var user in userManager.Users.ToList())
            {
                if (!await userManager.IsInRoleAsync(user, AdminRole))
                {
                    var result = await userManager.AddToRoleAsync(user, AdminRole);
                    if (!result.Succeeded)
                        _logger.LogError("{UserId} kullanıcısına Admin rolü atanamadı.", user.Id);
                }

                if (await userManager.IsInRoleAsync(user, LegacyEditorRole))
                {
                    var removeResult = await userManager.RemoveFromRoleAsync(user, LegacyEditorRole);
                    if (!removeResult.Succeeded)
                        _logger.LogWarning("{UserId} kullanıcısından eski Editor rolü kaldırılamadı.", user.Id);
                }
            }

            // Eski sürümden kalan ve artık kullanılmayan Editor rolünü temizler.
            var legacyEditorRole = await roleManager.FindByNameAsync(LegacyEditorRole);
            if (legacyEditorRole != null)
            {
                var deleteResult = await roleManager.DeleteAsync(legacyEditorRole);
                if (!deleteResult.Succeeded)
                    _logger.LogWarning("Eski Editor rolü silinemedi; rol artık yetkilendirmede kullanılmıyor.");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
