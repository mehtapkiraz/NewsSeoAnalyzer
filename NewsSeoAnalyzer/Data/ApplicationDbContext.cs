using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Models;
using NewsSeoAnalyzer.Services;
using System.Collections.Generic;

namespace NewsSeoAnalyzer.Data
{
    // Uygulama modelleri ile SQL Server arasındaki köprüdür.
    // IdentityDbContext mirası sayesinde kullanıcı ve rol tabloları da aynı veritabanında tutulur.
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        // DbSet özellikleri C# tarafında veritabanı tablolarını temsil eder.
        public DbSet<RssSource> RssSources { get; set; }
        public DbSet<News> News { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // Aynı temizlenmiş URL'nin iki kez kaydedilmesini veritabanı seviyesinde engeller.
            builder.Entity<News>()
                .HasIndex(news => news.NormalizedUrl)
                .IsUnique()
                .HasFilter("[NormalizedUrl] IS NOT NULL");

            // Dashboard'daki "son haberler" sorgusunun tüm tabloyu sıralamasını önler.
            builder.Entity<News>()
                .HasIndex(news => news.CreatedDate)
                .IsDescending();

        }

        // Senkron kayıt yapılmadan önce haber adreslerini standart biçime getirir.
        public override int SaveChanges()
        {
            NormalizeNewsUrls();
            return base.SaveChanges();
        }

        // Asenkron kayıt yolunda da aynı URL normalizasyonunun atlanmamasını sağlar.
        public override Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            NormalizeNewsUrls();
            return base.SaveChangesAsync(cancellationToken);
        }

        // Yalnızca yeni eklenen veya değiştirilen haberleri dolaşır; gereksiz kayıtları işlemez.
        private void NormalizeNewsUrls()
        {
            foreach (var entry in ChangeTracker.Entries<News>()
                         .Where(entry => entry.State is EntityState.Added or EntityState.Modified))
            {
                entry.Entity.NormalizedUrl = string.IsNullOrWhiteSpace(entry.Entity.Url)
                    ? null
                    : NewsUrlNormalizer.Normalize(entry.Entity.Url);
            }
        }
    }
}
