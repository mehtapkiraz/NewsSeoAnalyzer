using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;

var builder = WebApplication.CreateBuilder(args);

// Uygulamanın açılış dosyasıdır. Aşağıdaki ilk bölüm, kullanılacak bütün
// framework bileşenlerini ve proje servislerini Dependency Injection kabına kaydeder.

// MVC ve Identity sayfaları
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

// Veritabanı bağlantısı
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions =>
        {
            // SQL geçici olarak ulaşılamazsa uygulamanın uzun süre donmuş görünmesini önler.
            sqlOptions.CommandTimeout(15);
            sqlOptions.EnableRetryOnFailure(
                maxRetryCount: 2,
                maxRetryDelay: TimeSpan.FromSeconds(2),
                errorNumbersToAdd: null);
        }));

// Kullanıcı kayıt ve giriş sistemi
builder.Services
    .AddDefaultIdentity<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 6;
    })
    .AddRoles<IdentityRole>()
    // Bütün kullanıcı oluşturma yollarında şifrenin en fazla 15 karakter olmasını zorunlu kılar.
    .AddPasswordValidator<MaximumPasswordLengthValidator>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddScoped<
    IUserClaimsPrincipalFactory<ApplicationUser>,
    ApplicationUserClaimsPrincipalFactory>();

// Uygulamadaki bütün sayfalarda giriş zorunluluğu
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Giriş yapılmadığında yönlendirilecek sayfa
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
});

// Uygulama servisleri
builder.Services.AddSingleton<IExternalUrlValidator, SafeExternalUrlService>();
builder.Services.AddHttpClient<RssService>(client =>
    client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false
    });
builder.Services.AddHttpClient<MetaAnalysisService>();
builder.Services.AddScoped<SeoAnalysisService>();
builder.Services.AddHttpClient<GeminiService>();
builder.Services.AddHttpClient<WebPageContentService>();
builder.Services.AddHttpClient<StructuredDataAnalysisService>();
builder.Services.AddHttpClient<PageSpeedInsightsService>(client =>
    client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHostedService<IdentityBootstrapService>();
builder.Services.AddHostedService<RssBackgroundService>();

// Kayıt işlemleri bittikten sonra çalışabilir web uygulaması oluşturulur.
var app = builder.Build();

// Uygulama her açıldığında bekleyen EF Core migration'larını güvenli biçimde uygular.
// Scope kullanılması, işlem sonunda DbContext'in doğru şekilde kapatılmasını sağlar.
await using (var migrationScope = app.Services.CreateAsyncScope())
{
    var dbContext = migrationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await dbContext.Database.MigrateAsync();
}

// Beklenmeyen exception'lar her ortamda kullanıcı dostu hata sayfasına gönderilir.
app.UseExceptionHandler("/Home/Error?statusCode=500");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// 404 ve diğer hata durum kodlarında uygulamanın ortak hata ekranını çalıştırır.
app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

// Önce kullanıcının kimliği belirlenir, ardından ilgili sayfaya yetkisi kontrol edilir.
// Middleware sırası güvenlik açısından önemlidir.
app.UseAuthentication();
app.UseAuthorization();

// /Controller/Action/Id biçimindeki varsayılan MVC adres düzenini tanımlar.
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

// Web sunucusunu başlatır ve gelen istekleri dinlemeye devam eder.
app.Run();
