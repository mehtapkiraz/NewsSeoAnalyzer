using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

namespace NewsSeoAnalyzer.Controllers
{
    // Yeni hesap oluşturma ve kullanıcıları listeleme işlemleri yalnızca Admin'e açıktır.
    [Authorize(Roles = IdentityBootstrapService.AdminRole)]
    public sealed class UsersController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public UsersController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager)
        {
            _userManager = userManager;
            _signInManager = signInManager;
        }

        // Kayıtlı kullanıcıları ve atanmış rollerini yönetim ekranında listeler.
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var users = await _userManager.Users
                .AsNoTracking()
                .OrderBy(user => user.Email)
                .ToListAsync(cancellationToken);

            var model = new List<UserListItemViewModel>();
            foreach (var user in users)
            {
                model.Add(new UserListItemViewModel
                {
                    Id = user.Id,
                    Email = user.Email ?? user.UserName ?? "-",
                    FullName = string.IsNullOrWhiteSpace(user.DisplayName)
                        ? "İsim belirtilmemiş"
                        : user.DisplayName,
                    Role = IdentityBootstrapService.AdminRole
                });
            }

            return View(model);
        }

        // Yeni Admin kullanıcısı oluşturma formunu gösterir.
        [HttpGet]
        public IActionResult Create()
        {
            return View(new CreateUserViewModel());
        }

        // Mevcut kullanıcının ad-soyad düzenleme formunu gösterir.
        [HttpGet]
        public async Task<IActionResult> EditName(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
                return NotFound();

            return View(new EditUserNameViewModel
            {
                Id = user.Id,
                Email = user.Email ?? user.UserName ?? "-",
                FirstName = user.FirstName,
                LastName = user.LastName
            });
        }

        // Hesap silinmeden önce kullanıcı bilgilerini gösteren onay ekranını açar.
        [HttpGet]
        public async Task<IActionResult> Delete(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
                return NotFound();

            if (_userManager.GetUserId(User) == user.Id)
            {
                TempData["ErrorMessage"] = "Giriş yaptığınız kendi hesabınızı silemezsiniz.";
                return RedirectToAction(nameof(Index));
            }

            return View(new DeleteUserViewModel
            {
                Id = user.Id,
                FullName = string.IsNullOrWhiteSpace(user.DisplayName)
                    ? "İsim belirtilmemiş"
                    : user.DisplayName,
                Email = user.Email ?? user.UserName ?? "-"
            });
        }

        // Onaylanan hesabı Identity üzerinden siler; ilişkili rol ve claim kayıtları da temizlenir.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
                return NotFound();

            if (_userManager.GetUserId(User) == user.Id)
            {
                TempData["ErrorMessage"] = "Giriş yaptığınız kendi hesabınızı silemezsiniz.";
                return RedirectToAction(nameof(Index));
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                TempData["ErrorMessage"] = "Kullanıcı silinemedi. Lütfen tekrar deneyiniz.";
                return RedirectToAction(nameof(Index));
            }

            TempData["SuccessMessage"] = $"{user.Email} kullanıcısı silindi.";
            return RedirectToAction(nameof(Index));
        }

        // Ad ve soyadı doğrulayıp mevcut Identity kullanıcısına kaydeder.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditName(EditUserNameViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.FindByIdAsync(model.Id);
            if (user == null)
                return NotFound();

            user.FirstName = model.FirstName.Trim();
            user.LastName = model.LastName.Trim();
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                AddIdentityErrors(result);
                return View(model);
            }

            if (_userManager.GetUserId(User) == user.Id)
                await _signInManager.RefreshSignInAsync(user);

            TempData["SuccessMessage"] = "Kullanıcının ad ve soyadı güncellendi.";
            return RedirectToAction(nameof(Index));
        }

        // Formu doğrular, benzersiz hesabı oluşturur ve Admin rolünü kullanıcıya atar.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateUserViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim();
            if (await _userManager.FindByEmailAsync(email) != null)
            {
                ModelState.AddModelError(nameof(model.Email), "Bu e-posta adresi zaten kayıtlıdır.");
                return View(model);
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = model.FirstName.Trim(),
                LastName = model.LastName.Trim()
            };

            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
            {
                AddIdentityErrors(createResult);
                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityBootstrapService.AdminRole);
            if (!roleResult.Succeeded)
            {
                // Rol atanamazsa yetkisiz ve kullanılamayan hesap bırakmamak için oluşturulan kayıt geri alınır.
                await _userManager.DeleteAsync(user);
                AddIdentityErrors(roleResult);
                return View(model);
            }

            TempData["SuccessMessage"] = $"{email} kullanıcısı Admin yetkisiyle oluşturuldu.";
            return RedirectToAction(nameof(Index));
        }

        // Identity'nin parola ve kullanıcı doğrulama hatalarını forma aktarır.
        private void AddIdentityErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }
    }
}
