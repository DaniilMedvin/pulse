using Microsoft.EntityFrameworkCore;
using Pulse.Api.Checks;
using Pulse.Api.Monitors;
using Pulse.Api.Users;

namespace Pulse.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<SiteMonitor> Monitors => Set<SiteMonitor>();
    public DbSet<Check> Checks => Set<Check>();
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Статус строкой: читается в psql и не ломается, если переставить значения enum
        modelBuilder.Entity<SiteMonitor>()
            .Property(m => m.LastStatus)
            .HasConversion<string>();

        // Проверки удаляет сама база (ON DELETE CASCADE): DELETE монитора идёт через ExecuteDeleteAsync, мимо каскада EF
        modelBuilder.Entity<Check>()
            .HasOne<SiteMonitor>()
            .WithMany()
            .HasForeignKey(c => c.MonitorId)
            .OnDelete(DeleteBehavior.Cascade);

        // Сводка по монитору за период: WHERE monitor_id = ? AND checked_at >= ?
        modelBuilder.Entity<Check>()
            .HasIndex(c => new { c.MonitorId, c.CheckedAt });

        // Мониторы удаляет база вместе с пользователем (ON DELETE CASCADE), а с ними — их проверки (D16)
        modelBuilder.Entity<SiteMonitor>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Вход ищет по логину; уникальность держит база, а не проверка перед INSERT
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Login)
            .IsUnique();
    }
}
